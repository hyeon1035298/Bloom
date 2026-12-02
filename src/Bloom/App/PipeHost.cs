using System;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Core;

namespace Bloom.App;

/// The accept loop every pipe server of Bloom runs (AddonPipe, LinePipe, the approval pipe, the MCP pipe): a pipe only
/// this Windows user can open, served only when Bloom's own account made it, each connection handed on and the next
/// one waited for. What a connection says and how long it may take is the caller's.
internal static class PipeHost
{
    /// How long the loop waits before it tries a pipe again that could not be made or served.
    public static readonly TimeSpan Retry = TimeSpan.FromSeconds(5);

    /// Serves the pipe `name` until `stop`: each connection that `admit` lets in (all, without one) goes to `connected`,
    /// which owns it from then on; any other is closed. `what` names the pipe in the log; `retry` replaces Retry.
    public static async Task Accept(string name, string what, Action<NamedPipeServerStream> connected, CancellationToken stop,
        Func<NamedPipeServerStream, bool>? admit = null, TimeSpan? retry = null)
    {
        bool told = false;
        while (!stop.IsCancellationRequested)
        {
            NamedPipeServerStream? pipe = null;
            try
            {
                pipe = new NamedPipeServerStream(name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                // A later instance of a name takes the first instance's security, so a pipe another account made first
                // with an open ACL would let anyone in: Bloom serves only a pipe its own account made.
                if (!OwnPipe(pipe))
                {
                    pipe.Dispose();
                    if (!told) Log.Write($"[{what}] made by another account; not served");
                    told = true;
                    if (!await Wait(retry ?? Retry, stop)) return;
                    continue;
                }
                await pipe.WaitForConnectionAsync(stop);
            }
            catch (OperationCanceledException)
            {
                pipe?.Dispose();
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                pipe?.Dispose();
                if (!told) Log.Error(what, e); // once per run of failures; tried again every few seconds
                told = true;
                if (!await Wait(retry ?? Retry, stop)) return;
                continue;
            }
            told = false;
            if (admit is not null && !admit(pipe))
            {
                pipe.Dispose(); // the connections there are stay
                continue;
            }
            connected(pipe);
        }
    }

    /// The retry delay; false when Bloom quits meanwhile.
    private static async Task<bool> Wait(TimeSpan delay, CancellationToken stop)
    {
        try
        {
            await Task.Delay(delay, stop);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    /// The pipe's owner is Bloom's account (CurrentUserOnly sets the token's owner, which for an elevated
    /// administrator is the Administrators group).
    internal static bool OwnPipe(NamedPipeServerStream pipe)
    {
        using var me = WindowsIdentity.GetCurrent();
        var owner = pipe.GetAccessControl().GetOwner(typeof(SecurityIdentifier));
        return owner is not null && (owner == me.User || owner == me.Owner);
    }
}
