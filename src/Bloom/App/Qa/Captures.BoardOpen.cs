using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Bloom.Board.App;
using Bloom.Board.Core;
using Bloom.Core;
using Bloom.Ui;
using Bloom.Ui.Board;

namespace Bloom.App;

/// `--qa-set board-open`: what opening a board costs, with no picture taken. One board of pictures and notes among five,
/// opened off the screen and closed again Rounds times: the time from the call to the first frame drawn, and what the
/// process holds before it, with the board open and at rest, and after it is closed. In board-open.txt.
internal static partial class Captures
{
    private const int OpenRounds = 6;

    private static async Task BoardOpenCost(Host host, Launcher w, string dir)
    {
        var log = new StringBuilder();
        bool offscreen = BoardWindow.OffScreenForQa;
        BoardWindow.OffScreenForQa = true;
        try
        {
            string png = Path.Combine(dir, "open-ref.png");
            SavePng(Dashboard(), png);
            string boardId = "";
            for (int i = 0; i < 5; i++) boardId = await MeasuredBoard(host.Boards, png, i);
            await Task.Delay(1500);

            for (int round = 1; round <= OpenRounds; round++)
            {
                long before = Held();
                var clock = Stopwatch.StartNew();
                if (host.OpenBoard(boardId) is not { } window)
                {
                    log.AppendLine("board: not opened");
                    return;
                }
                double shown = clock.Elapsed.TotalMilliseconds;
                var drawn = new TaskCompletionSource<double>();
                window.ContentRendered += (_, _) => drawn.TrySetResult(clock.Elapsed.TotalMilliseconds);
                await Task.WhenAny(drawn.Task, Task.Delay(3000));
                await Task.Delay(1800);
                long open = Held();
                window.Close();
                await Task.Delay(1500);
                string first = drawn.Task.IsCompleted ? drawn.Task.Result.ToString("0", CultureInfo.InvariantCulture) : "none";
                log.AppendLine($"round {round}: call {shown:0} ms, first frame {first} ms, private {before} -> {open} MB open -> {Held()} MB closed");
            }
        }
        catch (Exception e)
        {
            log.AppendLine("error: " + e);
        }
        finally
        {
            BoardWindow.CloseAll();
            BoardWindow.OffScreenForQa = offscreen;
            await File.WriteAllTextAsync(Path.Combine(dir, "board-open.txt"), log.ToString());
        }
    }

    /// Twelve pictures and six notes, closed again.
    private static async Task<string> MeasuredBoard(BoardManager manager, string png, int number)
    {
        string id = manager.Create(Tr($"보드 {number + 1}", $"Board {number + 1}")).Id;
        for (int i = 0; i < 12; i++) Host.AddImageCard(manager, id, png);
        var session = manager.Open(id);
        string batch = BoardOpFactory.NewBatchId();
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        manager.ApplyLocal(id, [.. Enumerable.Range(0, 6).Select(i =>
        {
            var note = BoardItem.Create(BoardItemKind.Sticky, now);
            (note.X, note.Y, note.W, note.H, note.Z) = (-260, i * 220, 200, 200, 100 + i);
            note.Sticky!.Text = Tr("로고 크기 확인", "Check the logo size");
            return session.Ops.UpsertItem(note, batch);
        })]);
        await manager.CloseAsync(id);
        return id;
    }

    /// The process's private bytes in MB, once what can be let go has been.
    private static long Held()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        using var process = Process.GetCurrentProcess();
        return process.PrivateMemorySize64 >> 20;
    }
}
