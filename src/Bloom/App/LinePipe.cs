using System;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Core;
using Bloom.Native;

namespace Bloom.App;

/// How a second start of Bloom hands one thing to the running Bloom: one line in, "ok" or "no" back, over a pipe only
/// this Windows user can open. DocHandoff hands a file over this way, SettingsHandoff a settings page.
internal static class LinePipe
{
    private static readonly UTF8Encoding Utf8 = new(false);

    /// The longest line a start may hand over (bytes): a full path at Windows' longest (32,767 characters, up to three
    /// bytes each in UTF-8) or a settings key, with room to spare. A longer one closes the connection unanswered.
    public const int MaxLine = 256 * 1024;

    /// How long a start that connected may take to say its line.
    private static readonly TimeSpan Quiet = TimeSpan.FromSeconds(5);

    /// What the running Bloom said to a line handed over.
    public enum Answer { Done, Refused, Silent }

    /// The running Bloom, from its start: every line handed over that is `acceptable` goes to `act` (true: done), and
    /// the answer back is "ok" or "no". `what` names the pipe in the log. `secret`: the lines may hold a key (a board
    /// share link), so a refused one is logged without its text.
    public static void Listen(string name, Func<string, bool> acceptable, Func<string, Task<bool>> act, string what, bool secret = false) =>
        _ = Task.Run(() => PipeHost.Accept(name, what + " pipe", pipe => _ = Task.Run(() => Serve(pipe, acceptable, act, what, secret)), CancellationToken.None));

    /// One start's line in, its answer out. A start that connects and says nothing is let go after a few seconds.
    private static async Task Serve(NamedPipeServerStream pipe, Func<string, bool> acceptable, Func<string, Task<bool>> act, string what, bool secret)
    {
        using (pipe)
        {
            try
            {
                var reader = new Ai.BoundedLineReader(pipe, MaxLine);
                using var writer = new StreamWriter(pipe, Utf8) { AutoFlush = true, NewLine = "\n" };
                using var quiet = new CancellationTokenSource(Quiet);
                string? line = await reader.ReadLineAsync(quiet.Token);
                bool done = line is not null && acceptable(line) && await act(line);
                if (!done) Log.Write(what + ": refused " + (secret ? "a line" : Shown(line)));
                await writer.WriteLineAsync(done ? "ok" : "no");
            }
            catch (Exception e) when (e is IOException or OperationCanceledException)
            {
                /* the start gave up waiting, never said anything, or said more than a line may hold */
            }
        }
    }

    /// A refused line as the log shows it: its start, on one line (any program of this user can send one).
    private static string Shown(string? line) => line is null ? "(nothing)"
        : new string(line.Take(200).Select(c => char.IsControl(c) || c is '\u2028' or '\u2029' ? '?' : c).ToArray()) + (line.Length > 200 ? "…" : "");

    /// Whether a Bloom serves the pipe now.
    public static bool Listening(string name) => Directory.EnumerateFiles(@"\\.\pipe\", name).Any();

    /// The handing start: Done once the running Bloom did it, Refused when it said no, Silent when it didn't answer in
    /// time; null when no Bloom serves the pipe (none yet, or it just ended) — the caller waits or starts one itself.
    public static Answer? Send(string name, string line, int answerMs)
    {
        if (!Listening(name)) return null; // no Bloom listening: no wait for one
        try
        {
            using var link = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            link.Connect(1000);
            // this start may own the foreground (Explorer gave it): the running Bloom gets to bring its window forward
            // (that Bloom only: with its id unknown, no other process gets the right)
            if (Win32.GetNamedPipeServerProcessId(link.SafePipeHandle, out uint pid)) Win32.AllowSetForegroundWindow((int)pid);
            using var writer = new StreamWriter(link, Utf8, leaveOpen: true) { NewLine = "\n", AutoFlush = true };
            writer.WriteLine(line);
            using var reader = new StreamReader(link, Utf8, leaveOpen: true); // the link closes last
            var answer = reader.ReadLineAsync();
            if (!answer.Wait(answerMs)) return Answer.Silent;
            return answer.Result is { } said ? said == "ok" ? Answer.Done : Answer.Refused : null; // closed without a word: it ended meanwhile
        }
        catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
        catch (AggregateException e) when (e.InnerException is IOException)
        {
            return null; // the Bloom went away before answering: whoever starts next does it
        }
    }
}
