using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Core;

namespace Bloom.Ai;

/// A chat CLI's long-lived process (`claude -p` on stream-json, `omp --mode rpc`): its input as a queue of lines, the end
/// of its stderr, a thread of its own that reads its output line by line, and its end. The session keeps its turns; whether
/// a started process becomes its own is the session's call, made under its own lock (Start's `publish`).
internal sealed class CliProcess : IDisposable
{
    /// How long a process whose input was closed gets to end on its own before it is ended with everything it started.
    private const int ExitGrace = 3000;

    /// One job for every chat CLI, never closed here: Windows closes it when Bloom's process ends, however it ends (quit,
    /// crash, Task Manager), and KILL_ON_JOB_CLOSE then ends the CLIs and what they started, a turn still going included.
    /// Null when Windows refused one: the CLIs then run outside a job.
    private static readonly Lazy<CommandJob?> BloomLifetime = new(CommandJob.Create);

    private readonly Process process;
    private readonly string name;
    private readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int closing; // 1 once it is being ended: by Dispose, or by a start that went no further

    public QueuedSessionInput Input { get; }
    public StderrTail Errors { get; } = new();
    public int Id { get; }

    private CliProcess(Process process, string name)
    {
        this.process = process;
        this.name = name;
        Id = process.Id;
        Input = new QueuedSessionInput(process.StandardInput, lines: true, e =>
        {
            Log.Error(name + " stdin", e);
            Kill();
        });
    }

    /// Starts `psi` (its streams redirected: Cli.RedirectedPsi). `publish` gets the running process and says, under the
    /// session's lock, whether it becomes the session's (false: the session ended or its start was cancelled meanwhile);
    /// from then on each line of its output goes to `line` and, after the last, `ended` runs, all on a reader thread named
    /// after `name` ("claude" → claude-out; the log names it too). Null when no process started or `publish` said no; a
    /// process that goes no further than that, or whose start throws, is ended at once.
    public static CliProcess? Start(ProcessStartInfo psi, string name, Func<CliProcess, bool> publish, Action<string> line, Action<CliProcess> ended)
    {
        var p = ChildProcess.Spawn(psi);
        if (p is null) return null;
        CliProcess? cli = null;
        bool reading = false;
        try
        {
            // joined as soon as it runs (Process.Start can't create it suspended, as ChildProcess does): what it starts from
            // then on, its MCP servers among them, joins with it; one that can't join runs as before
            if (BloomLifetime.Value is { } job && !job.Add(p.Handle)) Log.Write($"{name}: pid {p.Id} not in Bloom's job");
            cli = new CliProcess(p, name);
            if (!publish(cli)) return null;
            cli.BeginReading(line, ended);
            reading = true;
            return cli;
        }
        finally
        {
            if (!reading) Abandon(p, cli);
        }
    }

    private void BeginReading(Action<string> line, Action<CliProcess> ended)
    {
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null) Errors.Append(e.Data);
        };
        process.BeginErrorReadLine();
        new Thread(() => Read(line, ended)) { IsBackground = true, Name = name + "-out" }.Start();
    }

    private void Read(Action<string> line, Action<CliProcess> ended)
    {
        try
        {
            string? l;
            while ((l = process.StandardOutput.ReadLine()) is not null)
            {
                try
                {
                    line(l);
                }
                catch (Exception e)
                {
                    Log.Error(name + " line", e);
                }
            }
        }
        catch (Exception e)
        {
            Log.Error(name + " read", e);
        }
        Input.Dispose();
        ended(this);
    }

    /// A start that went no further: its input closes and the process is ended now; nothing waits for it.
    private static void Abandon(Process p, CliProcess? cli)
    {
        if (cli is not null)
        {
            Interlocked.Exchange(ref cli.closing, 1);
            cli.Input.Dispose();
        }
        try { p.Kill(true); }
        catch { /* startup failed or was cancelled after it had ended */ }
        p.Dispose();
        cli?.closed.TrySetResult();
    }

    /// Whether the process has ended (one let go by Dispose counts as ended).
    public bool HasExited
    {
        get
        {
            try { return process.HasExited; }
            catch (InvalidOperationException) { return true; }
        }
    }

    /// Ends the process and everything it started, now; its reader then sees the output end.
    public void Kill()
    {
        try { process.Kill(true); }
        catch { /* the reader reports a process that already ended */ }
    }

    /// Completes once the process is gone after Dispose (or after a start that went no further).
    public Task Closed => closed.Task;

    /// Closes its input (a CLI ends when it does) and, on a worker, gives it ExitGrace to end before it is ended with
    /// everything it started; Closed completes after that. Returns at once.
    public void Dispose()
    {
        if (Interlocked.Exchange(ref closing, 1) != 0) return;
        Input.Dispose();
        _ = Task.Run(() =>
        {
            try
            {
                if (!process.WaitForExit(ExitGrace)) process.Kill(true);
            }
            catch
            {
                /* gone */
            }
            finally
            {
                process.Dispose();
                closed.TrySetResult();
            }
        });
    }
}
