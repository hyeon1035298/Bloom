using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Bloom.Search;

/// A hidden command or an installer can open a program that stays open. Give the last of the
/// output time to arrive after the command exits, without waiting for that program to quit.
internal static class CommandOutput
{
    private static readonly TimeSpan Drain = TimeSpan.FromSeconds(2);

    /// No limit on the command itself. A cancelled search ends its process tree.
    internal static async Task<(int Code, string Output, string Error)> ReadAsync(Process process, CancellationToken stop)
    {
        using var drain = CancellationTokenSource.CreateLinkedTokenSource(stop);
        using var stdout = process.StandardOutput;
        using var stderr = process.StandardError;
        var output = Read(stdout);
        var error = Read(stderr);
        try
        {
            await process.WaitForExitAsync(stop).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            try { process.Kill(true); }
            catch (Exception e) when (e is InvalidOperationException or Win32Exception or AggregateException) { /* already gone or inaccessible */ }
        }
        drain.CancelAfter(Drain);
        var text = await Task.WhenAll(output, error).ConfigureAwait(false);
        stop.ThrowIfCancellationRequested();
        return (process.ExitCode, text[0], text[1]);

        async Task<string> Read(StreamReader reader)
        {
            var text = new StringBuilder();
            var buffer = new char[4096];
            try
            {
                int count;
                while ((count = await reader.ReadAsync(buffer.AsMemory(), drain.Token).ConfigureAwait(false)) > 0)
                    text.Append(buffer, 0, count);
            }
            catch (OperationCanceledException) when (drain.IsCancellationRequested) { /* keep what the command wrote */ }
            return text.ToString();
        }
    }
}
