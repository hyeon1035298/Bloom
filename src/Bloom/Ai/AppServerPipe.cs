using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Bloom.Ai;

/// The stdio ends of a running `codex app-server`, one JSON-RPC message per line each way (a test stands in for the
/// process).
internal sealed class AppServerPipe
{
    public int Id { get; init; }
    public required TextReader Output { get; init; }
    public required Func<string, CancellationToken, Task> Write { get; init; } // one message, flushed
    public required Action CloseInput { get; init; }
    public required Action Kill { get; init; } // the process and everything it started (WaitForExit tells when they're gone)
    public required Func<int, bool> WaitForExit { get; init; } // true once the process and every one it started are gone
    public Func<string> Errors { get; init; } = () => ""; // the tail of its stderr
    public Action Release { get; init; } = () => { };

    /// `codex app-server` as a child process in a job of its own (CommandJob: created suspended, joined, then resumed),
    /// so what it starts — Bloom's `--mcp` server, the relays, a command's sandbox — is in the job too: its exit is the
    /// job's last process gone, and ending it ends them all.
    public static AppServerPipe Spawn(ProcessStartInfo psi)
    {
        var env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in psi.Environment)
            if (value is not null) env[name] = value;
        string line = McpLaunch.CommandLine(psi.FileName, string.Join(" ", psi.ArgumentList.Select(McpLaunch.Quote)));
        var job = CommandJob.Create() ?? throw new InvalidOperationException("codex app-server could not get a job of its own");
        ChildProcess p;
        try
        {
            p = ChildProcess.Start(line, psi.WorkingDirectory, env, job);
        }
        catch
        {
            job.Dispose();
            throw;
        }
        var utf8 = new UTF8Encoding(false);
        var output = new StreamReader(p.Output, utf8, false);
        var errors = new StreamReader(p.Error, utf8, false);
        var stderr = new StderrTail();
        new Thread(() =>
        {
            try
            {
                string? l;
                while ((l = errors.ReadLine()) is not null) stderr.Append(l);
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException)
            {
                /* released */
            }
        })
        { IsBackground = true, Name = "codex-app-err" }.Start();
        var input = p.Input;
        return new AppServerPipe
        {
            Id = p.Id,
            Output = output,
            Write = async (message, token) =>
            {
                await input.WriteAsync(utf8.GetBytes(message + "\n"), token).ConfigureAwait(false);
                await input.FlushAsync(token).ConfigureAwait(false);
            },
            CloseInput = () =>
            {
                try { input.Dispose(); }
                catch (IOException) { /* closed */ }
            },
            Kill = () =>
            {
                try { job.Terminate(); }
                catch (ObjectDisposedException) { /* released: nothing was left */ }
            },
            WaitForExit = ms =>
            {
                try { return job.WaitEmpty(ms); }
                catch (ObjectDisposedException) { return true; }
            },
            Errors = () => stderr.Text().Trim(),
            Release = () =>
            {
                output.Dispose();
                errors.Dispose();
                p.Dispose();
                job.Dispose();
            },
        };
    }
}
