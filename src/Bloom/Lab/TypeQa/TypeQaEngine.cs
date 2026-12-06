using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Addons;
using Bloom.Ai;
using Bloom.Core;

namespace Bloom.Lab;

/// The type-qa engine: a portable Python with the type-qa package (sourceless) and its adapter `bloom_typeqa`, fetched
/// from this repository's release on first use into Local\lab\engines\typeqa\<version>. The zip is checked against
/// Sha256 before anything is unpacked, unpacked into a staging folder beside the target and renamed in, so a half
/// install is never used. Every call starts the engine hidden inside a job of its own; cancelling ends it and all it
/// started.
internal static class TypeQaEngine
{
    public const string Version = "1.0.0";

    /// SHA-256 of the release asset typeqa-engine-<Version>-win-x64.zip; the asset must be published from this build.
    internal const string Sha256 = "386a582e0781e50263594f31738c1e8c4153be8ad0169b8588f4e98c82b0d2d3";

    internal const string Url = "https://github.com/hyeon1035298/Bloom/releases/download/typeqa-engine-" + Version + "/typeqa-engine-" + Version + "-win-x64.zip";

    /// No more is read from the server than this (the zip is about 80 MB).
    private const long MaxZipBytes = 300L << 20;

    /// The share of the progress the download takes; unpacking takes the rest.
    private const double DownloadShare = 0.85;

    private const string PythonExe = "python.exe", VersionFile = "ENGINE_VERSION.txt", Module = "bloom_typeqa";
    private const string EnginesFolder = @"lab\engines\typeqa";

    private static readonly SemaphoreSlim InstallGate = new(1, 1);

    public static string Folder => Paths.InLocal(EnginesFolder + @"\" + Version);

    public static bool Installed => IsEngine(Folder);

    /// A folder holding this version of the engine.
    internal static bool IsEngine(string folder)
    {
        try
        {
            return File.Exists(Path.Combine(folder, PythonExe)) && File.ReadAllText(Path.Combine(folder, VersionFile)).Trim() == Version;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// Downloads, checks and installs the engine. `progress`: 0–1. Null when installed (or already there), else the
    /// reason to show. Cancelling throws OperationCanceledException and leaves nothing behind.
    public static async Task<string?> Install(IProgress<double>? progress, CancellationToken ct)
    {
        await InstallGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (Installed) return null;
            string folder = Folder, zip = Path.Combine(Path.GetDirectoryName(folder)!, $".{Version}.{Guid.NewGuid():N}.zip.tmp");
            try
            {
                string sha;
                try
                {
                    sha = await Download(zip, progress, ct).ConfigureAwait(false);
                }
                catch (AddonDownloadException e)
                {
                    ct.ThrowIfCancellationRequested(); // a cancel comes out of the shared download steps as a network failure
                    Log.Error("typeqa-engine download", e);
                    return Tr("type-qa 엔진을 내려받지 못했습니다. 인터넷 연결을 확인한 뒤 다시 시도하세요.", "Couldn't download the type-qa engine. Check the internet connection and try again.");
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    Log.Error("typeqa-engine download", e);
                    return DiskError();
                }
                if (!HashMatches(sha, Sha256))
                {
                    Log.Write($"[typeqa-engine] SHA-256 {sha}, expected {Sha256}");
                    return Tr("내려받은 type-qa 엔진 파일이 올바르지 않습니다.", "The downloaded type-qa engine file isn't the expected one.");
                }
                return await Task.Run(() => Unpack(zip, folder, Scaled(progress, DownloadShare, 1), ct), ct).ConfigureAwait(false);
            }
            finally
            {
                TryDeleteFile(zip);
            }
        }
        finally
        {
            InstallGate.Release();
        }
    }

    /// Installs from a local engine zip (development: a build not published yet), without the release hash check.
    public static async Task<string?> Install(string localZip, IProgress<double>? progress, CancellationToken ct)
    {
        await InstallGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return await Task.Run(() => Unpack(localZip, Folder, progress, ct), ct).ConfigureAwait(false);
        }
        finally
        {
            InstallGate.Release();
        }
    }

    internal static bool HashMatches(string actual, string expected) =>
        actual.Length == 64 && string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);

    /// The fixed intake questions of `mode` (glyphs or compare). Throws InvalidOperationException when the engine fails.
    public static async Task<TypeQaQuestions> Questions(string mode, CancellationToken ct)
    {
        var (code, stdout, stderr) = await Exec(["questions", mode, "--json"], ct).ConfigureAwait(false);
        if (code != 0) throw Failed("questions", code, stderr);
        try
        {
            return TypeQaQuestions.Parse(stdout);
        }
        catch (InvalidDataException e)
        {
            throw new InvalidOperationException(e.Message, e);
        }
    }

    /// Runs type-qa with `args` (mode first, as the tool takes them, without --out) into `outDir`. Exit codes 0–3 are
    /// the tool's and come back in the result.
    public static async Task<TypeQaRun> Run(IReadOnlyList<string> args, string outDir, CancellationToken ct)
    {
        var (code, stdout, stderr) = await Exec(TypeQaRun.Arguments(args, outDir), ct).ConfigureAwait(false);
        return TypeQaRun.Read(code, stdout, stderr, outDir);
    }

    /// Cuts a finished glyphs run into its glyphs, with type-qa's own segmentation, into `outDir`.
    public static async Task<TypeQaPieces> Pieces(TypeQaRun measured, string outDir, CancellationToken ct)
    {
        if (!measured.Ok || measured.Report is null) throw new InvalidOperationException("type-qa pieces: the run has no report");
        var (code, _, stderr) = await Exec(["pieces", "--report", measured.Report, "--out", outDir], ct).ConfigureAwait(false);
        if (code != 0) throw Failed("pieces", code, stderr);
        try
        {
            return TypeQaPieces.Load(Path.Combine(outDir, TypeQaPieces.FileName));
        }
        catch (Exception e) when (e is InvalidDataException or IOException)
        {
            throw new InvalidOperationException(e.Message, e);
        }
    }

    /// Redraws the image with glyphs moved and scaled. `movesJson`: [{index, dx, dy, scale}] (px; scale about the glyph's
    /// anchor), kept beside `outPng` as <outPng>.moves.json. Returns `outPng`.
    public static async Task<string> Place(TypeQaPieces pieces, string movesJson, string outPng, CancellationToken ct)
    {
        try
        {
            System.Text.Json.JsonDocument.Parse(movesJson).Dispose();
        }
        catch (System.Text.Json.JsonException e)
        {
            throw new ArgumentException("moves: " + e.Message, nameof(movesJson), e);
        }
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPng))!);
        string moves = outPng + ".moves.json";
        await File.WriteAllTextAsync(moves, movesJson, new UTF8Encoding(false), ct).ConfigureAwait(false);
        var (code, _, stderr) = await Exec(["place", "--pieces", pieces.File, "--moves", moves, "--out", outPng], ct).ConfigureAwait(false);
        if (code != 0) throw Failed("place", code, stderr);
        return outPng;
    }

    private static InvalidOperationException Failed(string what, int code, string stderr) =>
        new($"type-qa {what} ended with {code}: {Tail(stderr)}");

    private static string Tail(string text, int max = 2000) => text.Length <= max ? text.Trim() : text[^max..].Trim();

    // ---- running ----

    /// The engine's command line: its python, isolated by its own ._pth, UTF-8, the adapter module and `args`.
    internal static string CommandLine(string folder, IReadOnlyList<string> args) =>
        string.Join(" ", new[] { Path.Combine(folder, PythonExe), "-B", "-X", "utf8", "-m", Module }.Concat(args).Select(McpLaunch.Quote));

    /// Bloom's environment for the engine: without Python's own variables (a user's PYTHONPATH or PYTHONHOME must not
    /// reach the engine's runtime), with UTF-8 output.
    internal static Dictionary<string, string> Environment(IDictionary current)
    {
        var env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (DictionaryEntry e in current)
            if (e.Key is string name && e.Value is string value && !name.StartsWith("PYTHON", StringComparison.OrdinalIgnoreCase)) env[name] = value;
        env["PYTHONIOENCODING"] = "utf-8";
        return env;
    }

    private static async Task<(int Code, string Stdout, string Stderr)> Exec(IReadOnlyList<string> args, CancellationToken ct)
    {
        string folder = Folder;
        if (!IsEngine(folder)) throw new InvalidOperationException("type-qa engine is not installed");
        using var job = CommandJob.Create() ?? throw new InvalidOperationException("type-qa engine could not get a job of its own");
        ChildProcess p;
        try
        {
            p = ChildProcess.Start(CommandLine(folder, args), folder, Environment(System.Environment.GetEnvironmentVariables()), job);
        }
        catch (Win32Exception e)
        {
            throw new InvalidOperationException("type-qa engine could not start: " + e.Message, e);
        }
        using var _ = p;
        p.Input.Dispose();
        var stdout = Task.Run(() => ReadAll(p.Output));
        var stderr = Task.Run(() => ReadAll(p.Error));
        try
        {
            await p.WaitForExitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            p.Kill();
            job.Kill();
            throw;
        }
        job.Kill(); // anything it left running ends with it
        return (p.ExitCode, await stdout.ConfigureAwait(false), await stderr.ConfigureAwait(false));
    }

    private static string ReadAll(Stream s)
    {
        try
        {
            using var reader = new StreamReader(s, new UTF8Encoding(false));
            return reader.ReadToEnd();
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException)
        {
            return "";
        }
    }

    // ---- installing ----

    /// Streams the release zip to `file`, hashing as it goes; returns the hex SHA-256.
    private static async Task<string> Download(string file, IProgress<double>? progress, CancellationToken ct)
    {
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(ct);
        using var response = await AddonDownload.Get(ApiClient.Shared, new Uri(Url), idle).ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.OK) throw new AddonDownloadException(AddonFailure.Network, $"HTTP {(int)response.StatusCode}");
        long total = response.Content.Headers.ContentLength ?? -1;
        if (total > MaxZipBytes) throw new AddonDownloadException(AddonFailure.Hash, $"{total} bytes");
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using var net = await AddonDownload.Net(() => response.Content.ReadAsStreamAsync(idle.Token)).ConfigureAwait(false);
        await using var to = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
        var buffer = new byte[81920];
        long done = 0;
        while (true)
        {
            idle.CancelAfter(DownloadIdle);
            int n = await AddonDownload.Net(() => net.ReadAsync(buffer, idle.Token).AsTask()).ConfigureAwait(false);
            if (n == 0) break;
            done += n;
            if (done > MaxZipBytes) throw new AddonDownloadException(AddonFailure.Hash, $"more than {MaxZipBytes} bytes");
            hash.AppendData(buffer, 0, n);
            await to.WriteAsync(buffer.AsMemory(0, n), ct).ConfigureAwait(false);
            if (total > 0) progress?.Report(DownloadShare * done / total);
        }
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    /// No byte from the server for this long ends the download.
    private static readonly TimeSpan DownloadIdle = TimeSpan.FromSeconds(30);

    private static IProgress<double>? Scaled(IProgress<double>? p, double from, double to) =>
        p is null ? null : new Progress<double>(v => p.Report(from + (to - from) * v));

    /// Unpacks `zip` into a staging folder beside `target` (an entry whose path would leave it refuses the whole zip),
    /// checks it is this version of the engine, and renames it in place of `target`. Null when done, else the reason.
    internal static string? Unpack(string zip, string target, IProgress<double>? progress, CancellationToken ct)
    {
        string parent = Path.GetDirectoryName(Path.GetFullPath(target))!;
        string staging = Path.Combine(parent, $".{Version}.{Guid.NewGuid():N}.tmp");
        string root = Path.GetFullPath(staging) + Path.DirectorySeparatorChar;
        try
        {
            Directory.CreateDirectory(staging);
            using (var archive = ZipFile.OpenRead(zip))
            {
                int i = 0, n = archive.Entries.Count;
                foreach (var entry in archive.Entries)
                {
                    ct.ThrowIfCancellationRequested();
                    string to = Path.GetFullPath(Path.Combine(staging, entry.FullName));
                    if (!to.StartsWith(root, StringComparison.OrdinalIgnoreCase) || Path.IsPathRooted(entry.FullName))
                        return Bad($"zip entry «{entry.FullName}» leaves the engine folder");
                    if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
                        Directory.CreateDirectory(to);
                    else
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                        entry.ExtractToFile(to, false);
                    }
                    progress?.Report((double)++i / n);
                }
            }
            if (!IsEngine(staging)) return Bad("the zip is not type-qa engine " + Version);
            if (Directory.Exists(target)) Directory.Delete(target, true);
            Directory.Move(staging, target);
            return null;
        }
        catch (InvalidDataException e)
        {
            return Bad(e.Message);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("typeqa-engine install", e);
            return DiskError();
        }
        finally
        {
            TryDeleteFolder(staging);
        }
    }

    private static string DiskError() =>
        Tr("type-qa 엔진을 설치하지 못했습니다. 디스크 공간과 권한을 확인하세요.", "Couldn't install the type-qa engine. Check disk space and permissions.");

    private static string Bad(string detail)
    {
        Log.Write("[typeqa-engine] " + detail);
        return Tr("type-qa 엔진 파일이 올바르지 않습니다.", "The type-qa engine file isn't valid.");
    }

    private static void TryDeleteFile(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            /* a scanner holds it: a later install leaves it as a stray temp file only */
        }
    }

    private static void TryDeleteFolder(string dir)
    {
        try
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            /* something in it is still open */
        }
    }
}
