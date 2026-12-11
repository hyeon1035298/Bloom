using System;
using System.IO;
using System.IO.Pipes;
using System.Threading.Tasks;
using Bloom.Core;

namespace Bloom.Board.Mcp;

/// `Bloom.exe --board-mcp [pipe]`: what Claude Code, T3 Code or another agent starts as the "bloom-board" MCP server.
/// It only carries the stdio lines to the running Bloom (BoardMcpHost) and back — no window, no WPF, no data folder.
/// Without a pipe name it is the installed Bloom's. It ends when either side closes.
internal static class BoardMcpBridge
{
    public static int Run(string? pipeName)
    {
        string pipe = string.IsNullOrEmpty(pipeName) ? Paths.Pipe(BoardMcpHost.PipeSuffix) : pipeName;
        try
        {
            using var link = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            link.Connect(3000);
            using var input = Console.OpenStandardInput();
            using var output = Console.OpenStandardOutput();
            var up = input.CopyToAsync(link);
            var down = link.CopyToAsync(output);
            int finished = Task.WaitAny(up, down);
            if (finished == 0)
            {
                // stdin closed (e.g. one-shot piped call): wait briefly for Bloom's final reply on stdout
                down.Wait(TimeSpan.FromSeconds(2));
            }
            return 0;
        }
        catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException)
        {
            // Bloom is not running (or is another user's): the agent sees the server fail and goes on without it
            Console.Error.WriteLine("Bloom is not running: " + e.Message);
            return 1;
        }
    }
}
