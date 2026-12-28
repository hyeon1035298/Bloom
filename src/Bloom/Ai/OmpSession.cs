using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Core;

namespace Bloom.Ai;

/// One long-lived `omp --mode rpc` process per conversation: omp keeps the context (nothing is re-sent each turn) and saves
/// it in a session of Bloom's own folder, so a closed chat resumes by id. Tools: web search at most (Settings.OmpSearch), and
/// MCP tools from the conversation's `.omp/mcp.json` (OmpMcp): Bloom's PC tool and the servers switched on in
/// 설정 > PC 작업 · MCP; no file or command tool of omp's own. omp can't ask the user (plain rpc mode has no UI), so Bloom asks in the chat
/// (Ask), as it does for Codex. The system prompt is Bloom's, replacing omp's (OmpCli).
/// Models are "provider/model" strings, the level is omp's --thinking. All events are raised on the reader thread.
internal sealed class OmpSession : IChatSession, IAsksInChat, IContextGauge
{
    /// Bloom's MCP server for omp chats (Host sets it): the command that relays to its pipe; null when omp chats don't get it.
    public static Func<(string command, string pipe)?>? PcTools;

    /// The other MCP servers switched on (read off the UI thread) and Bloom's relay that asks in the chat before each of
    /// their calls (Host).
    public static Func<Func<List<McpServerDef>>?>? PrepareMcp;
    public static Func<(string command, string pipe)>? Relay;

    private CliProcess? cli;
    private readonly object gate = new();
    private readonly InputDeliveryWatchdog interruptWatch = new();
    private int counter;
    private long turn;
    private long stopTurn = -1;
    private long endTicket; // an error end waiting to see whether omp retries; anything newer cancels it
    private bool ending, disposed, wroteText;
    private string? promptId;

    public string Model { get; }
    public string Effort { get; }
    public string? SessionId { get; private set; }
    public bool Busy { get; private set; }
    public DateTime LastUsed { get; private set; } = DateTime.UtcNow;
    public bool Alive => !ending && cli is { HasExited: false };

    public event Action<string>? SessionStarted;
    public event Action<string>? TextDelta;
    public event Action<string?>? Status;
    public event Action<bool, string?>? TurnEnded;
    public event Action<string>? Exited;

    public event Action<string>? AssistantText { add { } remove { } } // omp streams deltas

    // ── the model's memory: how full it is, and omp's tidying of it ─────────────────────────────
    public OmpUsage? Usage { get; private set; }
    public bool Compacting { get; private set; }
    public event Action? UsageChanged;
    public event Action<string, bool>? CompactNote;

    private bool compactTurn; // the turn is a "/compact" typed in the chat: the end of the tidy-up ends it
    private bool announced; // SessionStarted raised for this process
    private string? tidyWaiting; // the get_state after a successful tidy-up
    private long tidiedFrom = -1; // its tokens before (-1 = unknown)
    private string tidiedAction = "";
    private readonly StringBuilder local = new(); // what a slash command printed this turn

    // omp can't ask the user (plain rpc, no UI): Bloom's MCP server and proxy ask here, in this conversation's chat
    public event Action<ToolAsk>? ToolAsked;
    public event Action<string>? ToolAskWithdrawn;
    private PendingToolAsks? asks;

    private readonly string conversation; // the id the MCP relays name, so Bloom asks in this chat

    public OmpSession(string model, string effort, string conversation)
    {
        Model = model;
        Effort = effort;
        this.conversation = conversation;
    }

    /// An action Bloom's MCP server holds for the user: the chat shows the card, the call ends with the answer — or no,
    /// when the turn ends, it is stopped, or nobody answers within 9 minutes (the server's call timeout is 10).
    public Task<bool> Ask(string tool, string input)
    {
        lock (gate)
        {
            if (!Alive || !Busy || asks is null) return Task.FromResult(false);
            var ask = new ToolAsk(Guid.NewGuid().ToString("N"), tool, input, "");
            var done = asks.Add(ask.RequestId);
            if (!done.IsCompleted) ToolAsked?.Invoke(ask);
            return done;
        }
    }

    public void Answer(ToolAsk ask, bool allow)
    {
        lock (gate) asks?.Answer(ask.RequestId, allow);
    }

    /// The chat's instructions: Bloom's own, for a conversation (no files, no commands), with files the user asks for as fenced blocks.
    public static string SystemPrompt(bool search, bool pc = false) => ClaudeSession.SystemPrompt(null,
        "You are the assistant in a chat inside Bloom, a Windows launcher the user opens with the Win key. "
        + "This is a conversation, not a coding task: you have no tools of your own for files or commands" + (search ? " besides web search" : "") + ". "
        + OmpMcp.Prompt(pc)
        + "Files the user attached come in the message: text files inside <attachment name=\"…\"> blocks, pictures as images. "
        + "When the user asks for a file, put its whole content in a fenced code block whose info string is file:<name> "
        + "(for example ```file:summary.md), one block per file; Bloom saves each as a file the user can open or save. ",
        false, Settings.Current.AiTitles, search);

    private sealed record Startup(string? Cli, string Slug, string Prompt, bool Search, bool Pc,
        Func<List<McpServerDef>>? ReadMcp, (string command, string pipe)? PcServer, (string command, string pipe)? Relay, string? Resume);

    public bool Start(string? resume, out string? error)
    {
        var result = StartAsync(resume, CancellationToken.None).GetAwaiter().GetResult();
        error = result.Error;
        return result.Success;
    }

    public Task<SessionStart> StartAsync(string? resume, CancellationToken cancellation)
    {
        // read on the caller's thread (the UI's): the pipes of Bloom's MCP server start here, the settings are read here
        var s = Settings.Current;
        var pc = s.AiToolsOmp ? PcTools?.Invoke() : null;
        var reader = PrepareMcp?.Invoke();
        var relay = reader is null ? null : Relay?.Invoke();
        var plan = new Startup(s.OmpPath, AiModels.OmpSlug(Model) ?? Model, SystemPrompt(s.OmpSearch, pc is not null), s.OmpSearch, pc is not null, reader, pc, relay, resume);
        return Task.Run(() =>
        {
            bool ok = StartPrepared(plan, cancellation, out string? error);
            return new SessionStart(ok, error);
        }, cancellation);
    }

    private bool StartPrepared(Startup plan, CancellationToken cancellation, out string? error)
    {
        error = null;
        cancellation.ThrowIfCancellationRequested();
        string? exe = OmpCli.FindCli(plan.Cli);
        if (exe is null)
        {
            error = AiErrors.OmpMissing;
            return false;
        }
        CliProcess? published = null;
        bool refused = false;
        try
        {
            // An unavailable working or session folder is a failed start too: a waiting compact needs the result.
            string? mcp = OmpMcp.Config(conversation, plan.PcServer, plan.ReadMcp?.Invoke() ?? new(), plan.Relay);
            string work = OmpMcp.Prepare(conversation, mcp);
            var psi = OmpCli.Psi(exe, work);
            bool keep = plan.Resume is { Length: > 0 } && OmpCli.HasSession(plan.Resume);
            foreach (string a in OmpCli.ChatArgs(plan.Slug, Effort, plan.Prompt, OmpCli.SessionDir(), keep ? plan.Resume : null, plan.Search))
                psi.ArgumentList.Add(a);
            cancellation.ThrowIfCancellationRequested();
            var started = CliProcess.Start(psi, "omp", p =>
            {
                lock (gate)
                {
                    refused = ending || cancellation.IsCancellationRequested;
                    if (refused) return false;
                    cli = published = p;
                    SessionId = keep ? plan.Resume : null;
                    return true;
                }
            }, line => Handle(OmpEvent.Parse(line, needAnswer: !wroteText)), Ended);
            if (started is null)
            {
                error = refused ? AiErrors.Stopped : AiErrors.OmpStartFailed;
                return false;
            }
            Write(new { id = "state", type = "get_state" }); // the session's id, to resume it later
            Log.Write($"omp: started pid {started.Id} model {(plan.Slug.Length > 0 ? plan.Slug : "(default)")} effort {Effort} resume {(keep ? plan.Resume : "-")}");
            return true;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            Log.Error("omp start", e);
            lock (gate)
            {
                if (published is not null && ReferenceEquals(cli, published)) cli = null; // taken, then ended by its failed start
            }
            error = AiErrors.OmpStartFailed;
            return false;
        }
    }

    /// One rpc command line; false when the session has no process to take it.
    private bool Write(object command)
    {
        lock (gate)
        {
            if (cli is null || !Alive) return false;
            return cli.Input.Enqueue(_ => JsonSerializer.Serialize(command));
        }
    }

    public bool Send(string text, IReadOnlyList<string> images)
    {
        if (OmpCli.CompactCommand(text) is { } how)
        {
            lock (gate)
            {
                if (cli is null || !Alive || Busy || Compacting) return false;
                FinishCount();
                interruptWatch.Cancel();
                turn++;
                promptId = null;
                Busy = true;
                compactTurn = true;
                LastUsed = DateTime.UtcNow;
            }
            if (BeginCompact(how)) return true;
            Busy = false;
            compactTurn = false;
            return false;
        }
        lock (local) local.Clear();
        var pics = images.ToArray();
        lock (gate)
        {
            if (cli is null || !Alive || Busy) return false;
            FinishCount();
            interruptWatch.Cancel();
            turn++;
            asks?.Dispose();
            asks = new PendingToolAsks(id => ToolAskWithdrawn?.Invoke(id));
            Busy = true;
            LastUsed = DateTime.UtcNow;
            wroteText = false;
            string id = promptId = "p" + Interlocked.Increment(ref counter);
            if (cli.Input.Enqueue(token =>
            {
                var list = new List<object>();
                foreach (string image in pics)
                {
                    token.ThrowIfCancellationRequested();
                    if (File.Exists(image) && Chats.ImageType(image) is { } type)
                        list.Add(new { type = "image", data = Convert.ToBase64String(File.ReadAllBytes(image)), mimeType = type });
                }
                return JsonSerializer.Serialize(list.Count > 0 ? new { id, type = "prompt", message = text, images = list.ToArray() } : (object)new { id, type = "prompt", message = text });
            })) return true;
            Busy = false;
            return false;
        }
    }

    public bool Compact(string instructions)
    {
        lock (gate)
        {
            if (cli is null || !Alive || Busy || Compacting) return false;
            FinishCount();
        }
        return BeginCompact(instructions);
    }

    private bool BeginCompact(string instructions)
    {
        Compacting = true;
        bool sent = Write(instructions.Length > 0 ? new { id = "compact", type = "compact", customInstructions = instructions } : (object)new { id = "compact", type = "compact" });
        if (!sent)
        {
            Compacting = false;
            return false;
        }
        CompactNote?.Invoke(OmpEvent.CompactStartText(""), true);
        UsageChanged?.Invoke();
        return true;
    }

    public void RefreshUsage() => Write(new { id = "usage", type = "get_state" });

    /// The operation has already succeeded. The optional after-count must not hold the turn open.
    private async Task CountAfterTidy(OmpEvent e)
    {
        string id = "tidy-" + Interlocked.Increment(ref counter);
        lock (gate)
        {
            Compacting = false;
            tidyWaiting = id;
            tidiedFrom = e.Before;
            tidiedAction = e.Text;
            if (Usage is { } prior) Usage = new OmpUsage(null, prior.Window);
        }
        if (Write(new { id, type = "get_state" })) await Task.Delay(2000).ConfigureAwait(false);
        lock (gate)
        {
            if (tidyWaiting == id && !disposed) FinishCount();
        }
    }

    // A later prompt or compact has its own count. Close the earlier note without waiting for the old one.
    private void FinishCount()
    {
        if (tidyWaiting is not null) TidyDone(OmpEvent.CompactEndText(tidiedAction, tidiedFrom, -1, false, false));
    }

    /// A tidy-up (automatic or asked for) is over and the numbers after it are in: the finished line.
    private void TidyDone(string text)
    {
        tidyWaiting = null;
        if (compactTurn)
        {
            interruptWatch.Cancel();
            compactTurn = false;
            Busy = false;
            LastUsed = DateTime.UtcNow;
            TextDelta?.Invoke(text);
            TurnEnded?.Invoke(true, null);
        }
        else CompactNote?.Invoke(text, false);
    }

    public void Interrupt()
    {
        lock (gate)
        {
            asks?.Dispose();
            if (cli is not { } process || !Alive || !Busy || stopTurn == turn) return;
            long version = stopTurn = turn;
            var delivered = process.Input.EnqueueTracked(_ => JsonSerializer.Serialize(new { id = "stop", type = "abort" }));
            _ = interruptWatch.Watch(delivered, () =>
            {
                lock (gate)
                {
                    if (!Busy || turn != version || !ReferenceEquals(cli, process)) return;
                    // Retire this process before releasing the gate, so no new turn starts on it.
                    ending = true;
                    process.Input.Dispose();
                }
                process.Kill();
            });
        }
    }

    /// The process's output has ended (on its reader thread, its input already closed): a turn still going ends with the
    /// end of its stderr.
    private void Ended(CliProcess p)
    {
        interruptWatch.Cancel();
        lock (gate)
        {
            tidyWaiting = null;
            asks?.Dispose(); // the process is gone: nothing it asked can still be answered
        }
        string err = p.Errors.Text().Trim();
        Compacting = false;
        if (Busy)
        {
            Busy = false;
            compactTurn = false;
            string last = err.Length > 0 ? err.Split('\n')[^1].Trim() : "";
            TurnEnded?.Invoke(false, stopTurn == turn ? AiErrors.Stopped : last.Length > 0 ? AiErrors.Tail(err, AiErrors.ShownChars) : AiErrors.OmpNoAnswer);
        }
        Exited?.Invoke(err);
    }

    private void Handle(OmpEvent e)
    {
        if (e.PromptId is { Length: > 0 } id && id != promptId) return;
        switch (e.Kind)
        {
            case OmpKind.Delta:
                if (!Busy) break;
                wroteText = true;
                TextDelta?.Invoke(e.Text);
                break;
            case OmpKind.Status:
                Status?.Invoke(e.Text);
                break;
            case OmpKind.StatusClear:
                Status?.Invoke(null);
                break;
            case OmpKind.SessionId:
            case OmpKind.Usage:
                lock (gate)
                {
                    // A delayed snapshot carries an old session id as well as an old count.
                    if (e.StateId?.StartsWith("tidy-", StringComparison.Ordinal) == true && e.StateId != tidyWaiting) break;
                    if (e.Kind == OmpKind.SessionId && (!announced || e.Text != SessionId))
                    {
                        announced = true;
                        SessionId = e.Text;
                        SessionStarted?.Invoke(e.Text);
                    }
                    if (tidyWaiting is not null && e.StateId != tidyWaiting) break;
                    if (e.Usage is { } u) Usage = u;
                    if (tidyWaiting is not null) TidyDone(OmpEvent.CompactEndText(tidiedAction, tidiedFrom, e.Usage?.Tokens ?? -1, false, false));
                }
                UsageChanged?.Invoke();
                break;
            case OmpKind.Retry:
                Interlocked.Increment(ref endTicket);
                Status?.Invoke(e.Text);
                break;
            case OmpKind.CompactStart:
                Interlocked.Increment(ref endTicket); // an answer too long for the model: omp tidies up and tries again
                Compacting = true;
                CompactNote?.Invoke(OmpEvent.CompactStartText(e.Text), true);
                UsageChanged?.Invoke();
                break;
            case OmpKind.CompactEnd:
            case OmpKind.Compacted:
                if (e.Kind == OmpKind.Compacted || e.Detail == "done") _ = CountAfterTidy(e);
                else
                {
                    Compacting = false;
                    CompactNote?.Invoke(OmpEvent.CompactEndText(e.Text, -1, -1, e.Detail == "aborted", e.Detail == "skipped", e.Detail == "failed"), false);
                }
                UsageChanged?.Invoke();
                break;
            case OmpKind.CompactFailed:
                Compacting = false;
                // A refusal can quote the instructions sent with /compact.
                string reason = OmpEvent.CompactFailText(e.Text);
                Log.Write("omp compact: " + reason);
                lock (gate) TidyDone(reason);
                UsageChanged?.Invoke();
                break;
            case OmpKind.CommandOutput:
                if (Busy && !compactTurn)
                    lock (local) local.AppendLine(e.Text);
                break;
            case OmpKind.LocalDone:
                if (Busy && !compactTurn)
                {
                    long version;
                    lock (gate) version = turn;
                    _ = Task.Delay(250).ContinueWith(_ => EndLocal(version)); // its output can come just after this answer
                }
                break;
            case OmpKind.TurnEnded:
                if (!Busy) break; // an older omp's prompt_result after its agent_end
                long ticket = Interlocked.Increment(ref endTicket);
                if (!e.Ok && e.Detail == "agent_end") // omp says right after it whether it retries or tidies up first
                    _ = Task.Delay(400).ContinueWith(_ => EndTurn(e, ticket));
                else EndTurn(e, ticket);
                break;
        }
    }

    private void EndTurn(OmpEvent e, long ticket)
    {
        lock (gate)
        {
            if (!Busy || Interlocked.Read(ref endTicket) != ticket) return;
            interruptWatch.Cancel();
            asks?.Dispose();
            Busy = false;
            LastUsed = DateTime.UtcNow;
        }
        if (e.Ok && e.Text.Length > 0) TextDelta?.Invoke(e.Text);
        TurnEnded?.Invoke(e.Ok, e.Ok ? null : AiErrors.Head(e.Text, AiErrors.ShownChars));
        RefreshUsage();
    }

    /// A slash command that ran in omp itself: what it printed is the answer, and its turn (`version`) is over. Checked
    /// under the lock: that turn may have ended another way during the wait, and a new one started.
    private void EndLocal(long version)
    {
        string said;
        lock (gate)
        {
            if (!Busy || compactTurn || turn != version) return;
            lock (local)
            {
                said = local.ToString().Trim();
                local.Clear();
            }
            interruptWatch.Cancel();
            Busy = false;
            LastUsed = DateTime.UtcNow;
        }
        TextDelta?.Invoke(said.Length > 0 ? "```\n" + said + "\n```" : Tr("명령을 실행했습니다.", "Command executed."));
        TurnEnded?.Invoke(true, null);
        RefreshUsage(); // /new and /clear change what the model holds
    }

    private readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task Closed => closed.Task;

    /// Ends the session: its process's input closes, and Closed completes once the process is gone (CliProcess.Dispose).
    /// Never blocks the caller.
    public void Dispose()
    {
        bool again;
        CliProcess? p;
        lock (gate)
        {
            again = disposed;
            disposed = true;
            ending = true;
            interruptWatch.Cancel();
            asks?.Dispose();
            p = cli;
            cli = null;
        }
        if (p is null)
        {
            if (!again) closed.TrySetResult();
            return;
        }
        p.Dispose();
        _ = p.Closed.ContinueWith(_ => closed.TrySetResult(), TaskScheduler.Default);
    }
}
