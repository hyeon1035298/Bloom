using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Ai;
using Bloom.Core;

namespace Bloom.App;

/// Windows and the provider CLIs. Discovery never starts a process. Checks are short, silent and need no model
/// request. Login has its own terminal and browser; neither their output nor account details belong in the log.
internal partial class SetupRunner
{
    private static readonly TimeSpan CheckLimit = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan LoginLimit = TimeSpan.FromMinutes(10);

    public virtual string? Locate(string kind) => SetupPaths.Locate(kind);

    public virtual Task<string> InstallAsync(string kind, IProgress<(string, double?)> progress, CancellationToken ct) =>
        SetupDownload.InstallAsync(kind, SetupPaths.Root, progress, ct);

    public virtual Task ConnectAsync(string kind, string file, CancellationToken ct) => SetupPaths.ConnectAsync(kind, file, ct);

    public virtual Task ConnectFoundAsync(string kind, string file, CancellationToken ct) => SetupPaths.ConnectFoundAsync(kind, file, ct);

    /// The account the tool was signed in to is no longer on Bloom's list.
    public virtual bool AccountLeft(SetupTool tool) => tool.AccountId is { } id && AiAccounts.Find(id) is null;

    /// A retry uses the same added account. With the default selected, only an explicit sign-in can add one.
    public virtual AiAccount? Account(SetupTool tool, bool signIn)
    {
        if (signIn && UsageLogin.Running is not null) throw new SetupError(SetupError.OtherLogin);
        if (tool.Kind == "omp") return null;
        AiAccount account = tool.AccountId is { } id && AiAccounts.Find(id) is { IsDefault: false } found && found.Kind == tool.Kind
            ? found : AiAccounts.Chat(tool.Kind);
        if (account.Home is { } home && (!string.Equals(Path.GetDirectoryName(Path.GetFullPath(home)),
            Path.Combine(Paths.Local, "accounts"), StringComparison.OrdinalIgnoreCase)
            || !string.Equals(Path.GetFileName(home), account.Id, StringComparison.OrdinalIgnoreCase)))
            throw new SetupError(SetupError.SignIn);
        if (UsageLogin.SigningIn(account)) throw new SetupError(SetupError.OtherLogin);
        if (!signIn) return account;
        if (UsageLogin.Blocked(tool.Kind) is { } error) throw new SetupError(error);
        if (account.IsDefault) return AiAccounts.Add(tool.Kind);
        if (UsageLogin.Open(account)) throw new SetupError(SetupError.OtherLogin);
        return account;
    }

    public virtual async Task LoginAsync(SetupTool tool, AiAccount? account, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (account is not null)
        {
            // As in Settings, the terminal is the user's. Cancelling the wait leaves its login marker intact.
            if (await UsageLogin.Run(account).WaitAsync(ct) is { } error) throw new SetupError(error);
            return;
        }
        var psi = new ProcessStartInfo(tool.Path!) { UseShellExecute = false, WorkingDirectory = OmpCli.WorkDir() };
        psi.ArgumentList.Add("login");
        using var process = ChildProcess.Spawn(psi) ?? throw new SetupError(SetupError.Missing);
        // A closing dispatcher may never run the continuation of the wait.
        using var ending = ct.Register(() => Stop(process, tree: false));
        try
        {
            // Cancellation can come as the dispatcher goes away. Stopping this child
            // must not need another turn on that dispatcher.
            await process.WaitForExitAsync(ct).WaitAsync(LoginLimit, ct).ConfigureAwait(false);
            if (process.ExitCode != 0) throw new SetupError(SetupError.SignIn);
        }
        catch (Exception e) when (e is OperationCanceledException or TimeoutException)
        {
            Stop(process, tree: false); // never close a browser the login opened
            throw;
        }
    }

    [GeneratedRegex(@"(?<![\d.])\d{1,6}\.\d{1,6}\.\d{1,6}(?:\.\d{1,6})?(?![\d.])", RegexOptions.CultureInvariant)]
    private static partial Regex VersionNumber();

    public static string? VersionIn(string? text) => text is not null && VersionNumber().Match(text) is { Success: true } match ? match.Value : null;

    public async Task<string> VersionAsync(SetupTool tool, CancellationToken ct)
    {
        var result = await Command(tool, null, ["--version"], ct);
        if (result.code != 0 || VersionIn(result.output) is not { } version) throw new SetupError(SetupError.Check);
        return version;
    }

    public async Task<bool> SignedInAsync(SetupTool tool, AiAccount? account, CancellationToken ct)
    {
        // A new user's first check must not create the CLI's default home. Only the CLI reads an existing login.
        if (account is { IsDefault: true } && !Directory.Exists(tool.Kind == "claude" ? ClaudeWatch.Home : CodexAuth.DefaultHome()))
            return false;
        string[] args = tool.Kind switch
        {
            "claude" => ["auth", "status"],
            "chatgpt" => ["login", "status"],
            _ => ["usage", "accounts", "--json", "--no-extensions"],
        };
        var (code, output) = await Command(tool, account, args, ct);
        bool ready;
        try { ready = SignedIn(tool.Kind, code, output); }
        catch (JsonException) { throw new SetupError(SetupError.Check); }
        Write(tool, ready ? "Signed in" : "Sign-in required");
        return ready;
    }

    internal static bool SignedIn(string kind, int code, string output)
    {
        if (kind == "chatgpt")
        {
            if (code == 1 && output.Contains("Not logged in", StringComparison.OrdinalIgnoreCase)) return false;
            if (code == 0)
            {
                if (output.Contains("API key configured", StringComparison.OrdinalIgnoreCase)) return false;
                foreach (string line in output.Split('\n', StringSplitOptions.TrimEntries))
                    if (line.StartsWith("Logged in using ", StringComparison.OrdinalIgnoreCase))
                        return line.Equals("Logged in using ChatGPT", StringComparison.OrdinalIgnoreCase);
            }
        }
        else if (kind == "claude" && code is 0 or 1)
        {
            using var json = JsonDocument.Parse(output);
            var root = json.RootElement;
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("loggedIn", out var loggedIn))
            {
                if (code == 1 && loggedIn.ValueKind == JsonValueKind.False) return false;
                if (code == 0 && loggedIn.ValueKind == JsonValueKind.True)
                    return !root.TryGetProperty("authMethod", out var method) || method.ValueEquals("claude.ai");
            }
        }
        else if (kind == "omp" && code == 0)
        {
            using var json = JsonDocument.Parse(output);
            var root = json.RootElement;
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("accounts", out var accounts) && accounts.ValueKind == JsonValueKind.Array)
                return accounts.GetArrayLength() > 0;
        }
        throw new SetupError(SetupError.Check);
    }

    private async Task<(int code, string output)> Command(SetupTool tool, AiAccount? account, string[] args, CancellationToken ct)
    {
        var psi = Cli.RedirectedPsi(tool.Path!, tool.Kind == "omp" ? OmpCli.WorkDir() : OneShot.WorkDir());
        foreach (string arg in args) psi.ArgumentList.Add(arg);
        if (tool.Kind != "omp")
        {
            Cli.CleanEnvironment(psi);
            // Even a version check can initialise a program's configuration. It needs no real profile.
            string? home = account is null ? Directory.CreateDirectory(Path.Combine(Paths.Local, "setup", tool.Kind)).FullName : account.Home;
            AiAccounts.UseHome(psi, tool.Kind, home);
            if (tool.Kind == "claude")
                foreach (string variable in ClaudeUsage.QuietStart) psi.Environment[variable] = "1";
            psi.Environment["DISABLE_UPDATES"] = "1";
        }
        psi.Environment["NO_COLOR"] = "1";
        var (code, output, error) = await ExecuteAsync(psi, ct);
        Write(tool, $"{string.Join(' ', args)} = {code}");
        if (args[0] == "--version")
        {
            // Keep the CLI's diagnostics, never the status JSON, account list or interactive login output.
            string text = (output + "\n" + error).Trim();
            if (text.Length > 2048) text = text[..2048];
            if (text.Length > 0) Write(tool, ReportMask.Apply(ProblemReport.Mask(text, Paths.Home, Environment.UserName, Environment.MachineName)));
        }
        if (code == unchecked((int)0xc0000135)) throw new SetupError(SetupError.Runtime);
        if (code == unchecked((int)0xc000007b)) throw new SetupError(SetupError.System);
        // Codex writes login status to stderr. Do not pass warnings on stderr to the JSON readers.
        return (code, tool.Kind == "chatgpt" || args[0] == "--version" ? output + "\n" + error : output);
    }

    protected virtual async Task<(int code, string output, string error)> ExecuteAsync(ProcessStartInfo psi, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var process = ChildProcess.Spawn(psi) ?? throw new SetupError(SetupError.Missing);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        using var ending = ct.Register(() => Stop(process, tree: true));
        stop.CancelAfter(CheckLimit);
        try
        {
            process.StandardInput.Close();
            using var stdout = process.StandardOutput;
            using var stderr = process.StandardError;
            var output = Read(stdout, stop.Token);
            var error = Read(stderr, stop.Token);
            await process.WaitForExitAsync(stop.Token);
            // A child can keep a pipe open even after the checked process has exited.
            var lines = await Task.WhenAll(output, error).WaitAsync(stop.Token);
            return (process.ExitCode, lines[0], lines[1]);
        }
        catch
        {
            Stop(process, tree: true);
            throw;
        }
    }

    private static void Stop(Process process, bool tree)
    {
        try { process.Kill(tree); }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception or AggregateException) { /* already closed or inaccessible */ }
    }

    private static async Task<string> Read(StreamReader reader, CancellationToken ct)
    {
        const int limit = 128 * 1024;
        char[] chunk = new char[2048];
        var text = new StringBuilder();
        int n;
        while ((n = await reader.ReadAsync(chunk, ct)) > 0)
            text.Append(chunk, 0, Math.Min(n, limit - text.Length));
        return text.ToString();
    }

    public static void Write(SetupTool tool, string line)
    {
        if (tool.LogPath is not { } path) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (File.Exists(path) && new FileInfo(path).Length > 64 * 1024) File.WriteAllText(path, "");
            File.AppendAllText(path, $"{DateTimeOffset.Now:O} {line}\n");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* logging is optional */ }
    }
}
