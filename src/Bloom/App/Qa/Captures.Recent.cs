using System;
using System.IO;
using System.Threading.Tasks;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

internal static partial class Captures
{
    /// Part of toolviews-files. Use only a fresh demo's own folders. Stop at the question, never recycle.
    private static async Task RecentCaptureScreens(Host host, Launcher w, string dir)
    {
        if (!Demo.On || !Paths.IsDev) throw new InvalidOperationException("recent captures need --demo and --data");
        string folder = Directory.CreateDirectory(Path.Combine(dir, "captures")).FullName;
        var s = Settings.Current;
        var was = (s.CaptureQuickSave, s.CaptureFolder, Launch.SetClipboard);
        var copied = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
        Launch.SetClipboard = value => copied.TrySetResult(value);
        try
        {
            s.CaptureQuickSave = true;
            await InEachLook(dir, "empty-captures", async (p, _) =>
            {
                s.CaptureFolder = folder;
                await Shot(w, dir, p + "-r4-empty", Mode.Captures, "");
                s.CaptureFolder = Path.Combine(folder, "absent");
                await Shot(w, dir, p + "-r5-missing", Mode.Captures, "");
                w.Go(Mode.Root);
            });
            s.CaptureFolder = folder;
            var poster = MadeUpCapture(520, 244);
            var at = DateTime.Today.AddHours(10).AddMinutes(42);
            string first = Path.Combine(folder, CaptureFolder.FileName(at));
            string second = Path.Combine(folder, CaptureFolder.FileName(at.AddMinutes(-16)));
            SavePng(poster, first);
            SavePng(Dashboard(), second);
            File.SetLastWriteTime(first, at);
            File.SetLastWriteTime(second, at.AddMinutes(-16));
            string lens = Directory.CreateDirectory(Host.LensDir).FullName;
            File.Copy(first, Path.Combine(lens, "copy.png"), true);
            string other = Path.Combine(lens, "20261215-093500-100.png");
            SavePng(MadeUpText(Tr("빛의 온도", "The warmth of light")), other);
            File.SetLastWriteTime(other, at.AddMinutes(-67));
            SampleClips(host);
            await InEachLook(dir, "recent-captures", async (p, log) =>
            {
                w.Go(Mode.Clipboard);
                w.MoveForQa(3);
                await Task.Delay(450);
                await Snap(w, dir, p + "-r0-clipboard");
                var card = host.CopiedCard(Shot(poster, folder), poster, first);
                SaveFloatSheet(Path.Combine(dir, p + "-r6-cards.png"), NoticeWindow.Sheet(card),
                    NoticeWindow.Sheet(host.SavedCard(Shot(poster, folder), poster, first)));
                card.Buttons![^1].Run();
                await Task.Delay(600);
                await Snap(w, dir, p + "-r1-list");
                log.AppendLine($"{p}: {w.QaRowCount} rows, first {w.Selected?.Title}");
                w.MoveForQa(1);
                await Task.Delay(400);
                await Snap(w, dir, p + "-r2-selected");
                w.OpenActions();
                await Snap(w, dir, p + "-r3-actions");
                w.CloseActionsForQa();
                if (w.Selected is not { } item) throw new InvalidOperationException("no capture selected");
                if (RowDrag.Offered(item) != Native.ShellDrag.Copy || RowDrag.Paths(item) is not [var file] || file != second)
                    throw new InvalidOperationException("the chosen capture must drag as its file, copy only");
                var actions = w.ActionsFor(item);
                log.AppendLine($"{p}: {item.Title}, {actions.Count} actions, drag: copy only");
                w.RunAction(actions.Find(a => a.Danger)!);
                await Snap(w, dir, p + "-r7-question");
                w.CloseActionsForQa();
                w.QaQuery("093500");
                await Small(w, () => Snap(w, dir, p + "-r8-filter"));
                log.AppendLine($"{p}: filtered to {w.QaRowCount}, {w.Selected?.Title}");
                if (p == DrawnStyles[^1] + "-light")
                {
                    if (w.Selected?.Data is not RecentCapture { Lens: true } chosen || chosen.File != other)
                        throw new InvalidOperationException("missing Lens picture");
                    w.RunSelected(null);
                    var data = (System.Windows.DataObject)await copied.Task.WaitAsync(TimeSpan.FromSeconds(5));
                    log.AppendLine($"Enter: {string.Join(' ', data.GetFormats(false))}, saved files: {Directory.GetFiles(folder).Length}");
                }
                w.Go(Mode.Root);
            });
        }
        finally
        {
            if (w.Mode == Mode.Captures) w.Go(Mode.Root);
            (s.CaptureQuickSave, s.CaptureFolder, Launch.SetClipboard) = was;
        }
    }
}
