using System;
using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Threading.Tasks;

namespace Bloom.App;

/// Keep the native helpers beside Codex. The archive is authenticated first, but links, absolute paths,
/// device names, alternate streams and repeated files still have no place in a tool directory.
internal static class CodexPackage
{
    private const int MaxEntries = 512;
    private const long MaxUnpacked = 1536L * 1024 * 1024;

    public static async Task UnpackAsync(Stream archive, string directory, CancellationToken ct)
    {
        using var gzip = new GZipStream(archive, CompressionMode.Decompress, leaveOpen: true);
        await using var tar = new TarReader(gzip);
        long remaining = MaxUnpacked;
        int count = 0;
        while (await tar.GetNextEntryAsync(cancellationToken: ct) is { } entry)
        {
            if (++count > MaxEntries || entry.Length > remaining || entry.Name.Length > 240) throw new InvalidDataException();
            remaining -= entry.Length;
            string name = entry.Name.TrimEnd('/');
            foreach (string part in name.Split('/'))
                if (!Safe(part)) throw new InvalidDataException();
            if (entry.EntryType == TarEntryType.Directory) continue;
            if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile)) throw new InvalidDataException();
            string file = Path.Combine(directory, name);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await using var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
            if (entry.DataStream is { } input) await input.CopyToAsync(output, ct);
            if (output.Length != entry.Length) throw new InvalidDataException();
        }
        foreach (string path in new[] { "codex-package.json", "bin/codex.exe", "bin/codex-code-mode-host.exe", "codex-path/rg.exe",
            "codex-resources/codex-command-runner.exe", "codex-resources/codex-windows-sandbox-setup.exe" })
            if (!File.Exists(Path.Combine(directory, path))) throw new InvalidDataException();
    }

    private static bool Safe(string part)
    {
        if (part.Length == 0 || part.EndsWith('.')) return false;
        foreach (char c in part)
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.')) return false;
        string stem = part.Split('.')[0].ToUpperInvariant();
        return stem is not ("CON" or "AUX" or "NUL" or "PRN")
            && !(stem.Length == 4 && stem[..3] is "COM" or "LPT" && char.IsAsciiDigit(stem[3]));
    }
}
