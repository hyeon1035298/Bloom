using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Text.Json;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Bloom.Addons;
using Bloom.Ai;
using Bloom.Core;

namespace Bloom.App;

/// Standalone pages have their own pipe. No permission here admits a client to the Explorer or Run Card pipes.
internal static class TaskbarPipe
{
    private const int Most = 8;
    private static readonly Lock gate = new();
    private static readonly HashSet<NamedPipeServerStream> pages = [];
    private static int checking;

    internal static void Start(CancellationToken stop)
    {
        if (AddonHub.Offered)
            _ = Task.Run(() => PipeHost.Accept(Paths.Pipe("t3-page"), "taskbar pipe", p => Accept(p, stop), stop), stop);
    }

    /// A settings change ends all existing grants. The next connection starts with a fresh 'can'.
    internal static void Reset()
    {
        NamedPipeServerStream[] old;
        lock (gate) old = [.. pages];
        foreach (var pipe in old) pipe.Dispose();
    }

    private static void Accept(NamedPipeServerStream pipe, CancellationToken stop)
    {
        // A busy host may take a moment to answer. Don't hold up the accept loop, nor allocate a chat while waiting.
        if (Interlocked.Increment(ref checking) > Most)
        {
            Interlocked.Decrement(ref checking);
            pipe.Dispose();
            return;
        }
        _ = Task.Run(async () =>
        {
            using (pipe)
            {
                TaskbarPage? page;
                try
                {
                    page = TaskbarPage.From(pipe);
                }
                finally
                {
                    Interlocked.Decrement(ref checking);
                }
                if (page is null) return;
                using (page)
                {
                    lock (gate)
                    {
                        if (pages.Count >= Most || stop.IsCancellationRequested) return;
                        pages.Add(pipe);
                    }
                    try
                    {
                        await Serve(pipe, TaskbarDialog.For(page), stop);
                    }
                    catch (Exception e) when (e is IOException or OperationCanceledException or InvalidOperationException or JsonException)
                    {
                        // The page, the setting or Bloom went away.
                    }
                    finally
                    {
                        lock (gate) pages.Remove(pipe);
                    }
                }
            }
        }, CancellationToken.None); // Even on shutdown, release the pipe and the pending check.
    }

    /// Continue reading while T3 is answering: closing a page cancels pending work before its next call.
    internal static async Task Serve(NamedPipeServerStream pipe, TaskbarDialog chat, CancellationToken stop)
    {
        using var closed = CancellationTokenSource.CreateLinkedTokenSource(stop);
        using var peer = new RunCardPeer(pipe);
        var lines = Channel.CreateBounded<string>(new BoundedChannelOptions(8) { SingleReader = true, SingleWriter = true });
        var reader = new BoundedLineReader(pipe, AddonPipe.MaxLine);
        var drain = Dispatch();
        try
        {
            while (await reader.ReadLineAsync(closed.Token) is { } line)
                if (!lines.Writer.TryWrite(line)) break;
        }
        finally
        {
            closed.Cancel();
            lines.Writer.TryComplete();
            await drain;
        }

        async Task Dispatch()
        {
            try
            {
                await foreach (string line in lines.Reader.ReadAllAsync(closed.Token))
                {
                    closed.Token.ThrowIfCancellationRequested();
                    if (!await chat.Handle(line, response => peer.Send(response), closed.Token)) break;
                }
            }
            finally
            {
                closed.Cancel();
            }
        }
    }
}
