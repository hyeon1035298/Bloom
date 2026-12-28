using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Bloom.Addons;
using Bloom.Ai;

namespace Bloom.App;

/// One receipt per notice, scoped to a single pipe connection. No heartbeat or cache: a card can fold, leave the
/// screen, or be replaced by a different session between notices. Missing, late and out-of-order replies are safe.
internal sealed class RunCardDisplay(Func<string, bool> send)
{
    private const int MaxPending = 32;
    private static readonly TimeSpan Deadline = TimeSpan.FromMilliseconds(700);
    private readonly Dictionary<string, TaskCompletionSource<bool>> pending = new();
    private bool closed;
    private volatile IReadOnlySet<string>? companies;

    /// Whose sessions the hello said it has cards for (null: it named none, Claude Code's only).
    public void Advertise(IReadOnlySet<string>? names) => companies = names;

    public bool Supports(AgentTask turn) =>
        !turn.Headless && turn.Since != default && TaskbarChat.Session(turn.Key) is (var source, { Length: <= 512 })
        && (companies?.Contains(source) ?? source == RunCardProtocol.Claude);

    public async Task<bool> Check(AgentTask turn, string phase, string? requestId = null)
    {
        if (!Supports(turn) || TaskbarChat.Session(turn.Key) is not (_, var session)) return false;
        var reply = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        string id = Guid.NewGuid().ToString("N");
        lock (pending)
        {
            if (closed || pending.Count >= MaxPending) return false;
            pending.Add(id, reply);
        }
        try
        {
            if (!send(RunCardProtocol.VisibleLine(id, session, turn, phase, requestId))) return false;
            return await reply.Task.WaitAsync(Deadline).ConfigureAwait(false) && Supports(turn);
        }
        catch (TimeoutException)
        {
            return false;
        }
        finally
        {
            lock (pending) pending.Remove(id);
        }
    }

    public void Confirm(string id, bool visible)
    {
        lock (pending)
            if (pending.TryGetValue(id, out var reply)) reply.TrySetResult(visible);
    }

    public void Close()
    {
        lock (pending)
        {
            closed = true;
            foreach (var reply in pending.Values) reply.TrySetResult(false);
            pending.Clear();
        }
    }
}
