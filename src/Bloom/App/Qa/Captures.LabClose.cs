using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Lab;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-set labclose`: the AI chat window closed while an experiment runs (a screen whose run only says it runs, never
/// sent) hides instead and its run goes on; opened again it shows; closed again it closes for good a moment after the
/// run ends, the run never stopped. The same with the run left off-screen by opening another session, and a window
/// with nothing running closing at once. A screen out of sight holds no picture and reads it again when it comes back.
/// The ends while hidden each give a card (Notices.LabEnded: a done one, a failed one with its error); the stop by hand
/// none. Also the way to the lab and back to the chats. Off-screen, never activated; what happened is in labclose.txt
/// (each line ends ok or FAIL).
internal static partial class Captures
{
    private static async Task LabCloseCheck(Host host, Launcher w, string dir)
    {
        var log = new StringBuilder();
        Settings.Current.LabOn = true;
        Settings.Current.Notices = Settings.Current.NoticeDone = true;
        Notices.Quiet = true; // cards off-screen and silent
        Notices.QaResults = new List<string>();
        Settings.Save();
        Settings.Flush();
        void Check(string what, bool ok) => log.AppendLine($"{what}: {(ok ? "ok" : "FAIL")}");

        LabSession Session(string title)
        {
            var s = LabStore.New(LabKind.ImagePrompt);
            s.Title = title;
            s.Status = LabStatus.Running;
            LabStore.Save(s);
            return s;
        }

        ChatWindow Make(out Func<bool> closed)
        {
            var cw = new ChatWindow(host, host.Chats.New()) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, ShowActivated = false, Width = 1280, Height = 720 };
            bool gone = false;
            cw.Closed += (_, _) => gone = true;
            closed = () => gone;
            cw.Show();
            return cw;
        }

        // a run on screen
        var a = Make(out var aClosed);
        var run = new QaRunView(Session("labclose on screen"), a);
        a.ShowViewForQa(run);
        await Task.Delay(300);
        Check("on screen: its picture is read", run.HoldsPicture);
        a.Close();
        await Task.Delay(300);
        Check("closed while running: still there, hidden", !aClosed() && !a.IsVisible);
        Check("closed while running: the run goes on", run.Busy && run.Stopped == 0);
        Check("closed while running: its picture left memory", !run.HoldsPicture);
        a.Reopen();
        await Task.Delay(300);
        Check("opened again: shows", a.IsVisible && !aClosed());
        Check("opened again: its picture is read again", run.HoldsPicture);
        a.Close();
        await Task.Delay(300);
        Check("closed again: hidden", !aClosed() && !a.IsVisible);
        run.End();
        await Task.Delay(2500);
        Check("run ended while hidden: closed for good", aClosed());
        Check("run ended while hidden: never stopped", run.Stopped == 0);

        // a run left off-screen by opening another session
        var b = Make(out var bClosed);
        var off = new QaRunView(Session("labclose off screen"), b, fails: true);
        b.ShowViewForQa(off);
        var other = Session("labclose other");
        other.Status = LabStatus.Done;
        LabStore.Save(other);
        await Task.Delay(300);
        b.StudioForQa.ShowHome(false);
        Check("모두 보기 over a run: its picture left memory", !off.HoldsPicture);
        b.OpenSessionForQa(off.Session);
        await Task.Delay(300);
        Check("back from 모두 보기: its picture is read again", off.HoldsPicture);
        b.OpenSessionForQa(other);
        await Task.Delay(300);
        Check("left running off-screen: its picture left memory", off.Busy && !off.HoldsPicture);
        b.Close();
        await Task.Delay(300);
        Check("closed with a run off-screen: hidden", !bClosed() && !b.IsVisible);
        off.End();
        await Task.Delay(2500);
        Check("off-screen run ended: closed for good", bClosed());
        Check("off-screen run: never stopped", off.Stopped == 0);
        Check("cards: one done, one failed with its error", string.Join(" | ", Notices.QaResults) == "✓ labclose on screen | ✕ labclose off screen");
        log.AppendLine("cards: " + string.Join(" | ", Notices.QaResults));
        Notices.CaptureForQa(Path.Combine(dir, "labclose-cards.png"));

        // nothing running
        var c = Make(out var cClosed);
        c.ShowViewForQa(new QaRunView(Session("labclose idle"), c, running: false));
        await Task.Delay(300);
        c.Close();
        await Task.Delay(100);
        Check("closed with nothing running: closed at once", cClosed());

        // a run stopped by hand while hidden: no card
        var d = Make(out var dClosed);
        var stopped = new QaRunView(Session("labclose stopped"), d);
        d.ShowViewForQa(stopped);
        d.Close();
        stopped.StopByHand();
        await Task.Delay(2500);
        Check("stopped by hand while hidden: closed, no card", dClosed() && Notices.QaResults.Count == 2);
        Notices.QaResults = null;

        // a question left by opening another session is stopped, and its job is not listed as running
        var e = Make(out _);
        var asked = Session("labclose asked");
        asked.Status = LabStatus.Done;
        e.ShowViewForQa(new QaRunView(asked, e, running: false));
        IStudioOwner page = e;
        page.Send("?");
        await Task.Delay(300);
        Check("asked: it runs", page.Runs(asked));
        e.OpenSessionForQa(other);
        await Task.Delay(500);
        Check("left while it answered: no longer running", !page.Runs(asked));
        e.Close();

        // to the lab and back: the window looks as one that never left, in each style and after a switch of style there
        foreach (var (from, to) in new[] { (UiStyle.DefaultKey, UiStyle.DefaultKey), (UiStyle.GlassKey, UiStyle.GlassKey), (UiStyle.DefaultKey, UiStyle.GlassKey), (UiStyle.GlassKey, UiStyle.DefaultKey) })
        {
            string Shot(string name) => Path.Combine(dir, $"labclose-{from}-{to}-{name}.png");
            SettingEffects.UiStyle(from);
            var back = Make(out _);
            await Task.Delay(300);
            back.ShowLab();
            await Task.Delay(300);
            SettingEffects.UiStyle(to);
            await Task.Delay(300);
            back.Capture(Shot("lab"));
            ((IStudioOwner)back).BackToChats();
            var stayed = Make(out _);
            await Task.Delay(700);
            back.Capture(Shot("back"));
            stayed.Capture(Shot("stayed"));
            Check($"to the lab and back ({from}, {to}): as a window that stayed", File.ReadAllBytes(Shot("back")).AsSpan().SequenceEqual(File.ReadAllBytes(Shot("stayed"))));
            back.Close();
            stayed.Close();
        }

        await File.WriteAllTextAsync(Path.Combine(dir, "labclose.txt"), log.ToString());
    }

    /// A lab screen with one empty picture on its canvas, whose run only says it runs, until End; Stop counts the times a
    /// run under way was stopped.
    private sealed class QaRunView : LabView
    {
        private const int PictureWide = 640, PictureTall = 360, BytesPerPixel = 4;

        private readonly StudioStage stage = new();
        private readonly StudioPicture picture = new(
            wide => BitmapSource.Create(wide, PictureTall, 96, 96, PixelFormats.Bgra32, null, new byte[wide * PictureTall * BytesPerPixel], wide * BytesPerPixel),
            PictureWide, PictureTall);
        private bool running;
        private readonly bool fails;

        public QaRunView(LabSession session, ILabHost host, bool running = true, bool fails = false) : base(session, host)
        {
            this.running = running;
            this.fails = fails;
            Children.Add(stage);
            stage.Canvas.Show([new StudioBoard { Id = session.Id, Name = session.Title, Width = PictureWide, Height = PictureTall, Picture = picture }], null);
            if (running) Host.Saved(Session); // the run starts as a real one does: saved as running
        }

        public int Stopped { get; private set; }

        public bool HoldsPicture => picture.Source is not null;

        public override StudioStage Stage => stage;

        public override bool Busy => running;

        public void End()
        {
            running = false;
            Session.Status = fails ? LabStatus.Failed : LabStatus.Done;
            Session.Error = fails ? "labclose error" : null;
            Host.Saved(Session);
        }

        /// 중지 while the window is hidden: saved as stopped, as a real screen's run is.
        public void StopByHand()
        {
            running = false;
            Session.Status = LabStatus.Stopped;
            Host.Saved(Session);
        }

        public override void Stop()
        {
            if (!running) return;
            running = false;
            Stopped++;
        }

        /// Answers nothing until it is stopped, and is busy a moment longer, as a real screen's AI is while it ends.
        public override async Task<string?> FollowUp(string text, IReadOnlyList<string> files, CancellationToken ct)
        {
            running = true;
            await Task.Delay(Timeout.Infinite, ct).ContinueWith(_ => { }, TaskScheduler.Default);
            await Task.Delay(100, CancellationToken.None);
            running = false;
            ct.ThrowIfCancellationRequested();
            return null;
        }
    }
}
