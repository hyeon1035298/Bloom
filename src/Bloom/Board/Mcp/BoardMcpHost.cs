using System;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Ai;
using Bloom.App;
using Bloom.Core;

namespace Bloom.Board.Mcp;

/// The board MCP server in the running Bloom: JSON-RPC lines over a named pipe that only this Windows user can open,
/// reached through `Bloom.exe --board-mcp` (BoardMcpBridge). A pipe of its own, apart from the "pc" tool's (ADR 0003):
/// its name stays the same between starts, so an agent's MCP settings keep working.
internal sealed class BoardMcpHost : IDisposable
{
    public const string PipeSuffix = "board-mcp";
    public const int MaxConnections = 8;

    /// The longest message a relay may send (bytes); a longer one ends the session.
    internal const int MaxLine = 16 * 1024 * 1024;

    private static readonly TimeSpan Retry = TimeSpan.FromSeconds(1);

    private readonly BoardMcpHandler handler;
    private readonly CancellationTokenSource stop = new();
    private readonly CancellationToken stopped;
    private Task? acceptLoop;
    private int started;
    private int openConnections;
    private int disposed;

    public BoardMcpHost(BoardMcpHandler handler, string? pipeName = null)
    {
        this.handler = handler;
        PipeName = pipeName ?? Paths.Pipe(PipeSuffix);
        stopped = stop.Token;
    }

    public string PipeName { get; }

    /// Listens until Dispose; a second call does nothing.
    public void Start()
    {
        if (Interlocked.Exchange(ref started, 1) == 1) return;
        acceptLoop = Task.Run(() => PipeHost.Accept(PipeName, "board mcp pipe",
            pipe => _ = Task.Run(() => Serve(pipe)), stopped, admit: AdmitConnection, retry: Retry));
    }

    private bool AdmitConnection(NamedPipeServerStream _)
    {
        if (Interlocked.Increment(ref openConnections) <= MaxConnections) return true;
        Interlocked.Decrement(ref openConnections);
        return false;
    }

    /// Stops listening and ends the open sessions, a delete still waiting for the user included.
    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) == 1) return;
        stop.Cancel();
        try
        {
            acceptLoop?.Wait(TimeSpan.FromMilliseconds(500));
        }
        catch (AggregateException)
        {
            // canceled
        }
        stop.Dispose();
    }

    private async Task Serve(NamedPipeServerStream pipe)
    {
        try
        {
            using (pipe)
            {
                try
                {
                    var reader = new BoundedLineReader(pipe, MaxLine);
                    using var writer = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
                    while (await reader.ReadLineAsync(stopped).ConfigureAwait(false) is { } line)
                    {
                        if (line.Length == 0) continue;
                        if (await handler.Answer(line, stopped).ConfigureAwait(false) is { } reply)
                            await writer.WriteLineAsync(reply.AsMemory(), stopped).ConfigureAwait(false);
                    }
                }
                catch (Exception e) when (e is IOException or OperationCanceledException)
                {
                    /* the session ended, a message was longer than one may be, or Bloom is quitting */
                }
            }
        }
        finally
        {
            Interlocked.Decrement(ref openConnections);
        }
    }
}
