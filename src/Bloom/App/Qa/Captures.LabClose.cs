using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Lab;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-set labclose`: the AI chat window closed while an experiment runs (a screen whose run only says it runs, never
/// sent) hides instead and its run goes on; opened again it shows; closed again it closes for good a moment after the
/// run ends, the run never stopped. The same with the run left off-screen by opening another session, and a window
/// with nothing running closing at once. Off-screen, never activated; what happened is in labclose.txt (each line
/// ends ok or FAIL).
internal static partial class Captures
{
    private static async Task LabCloseCheck(Host host, Launcher w, string dir)
    {
        var log = new StringBuilder();
        Settings.Current.LabOn = true;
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
        a.Close();
        await Task.Delay(300);
        Check("closed while running: still there, hidden", !aClosed() && !a.IsVisible);
        Check("closed while running: the run goes on", run.Busy && run.Stopped == 0);
        a.Reopen();
        await Task.Delay(300);
        Check("opened again: shows", a.IsVisible && !aClosed());
        a.Close();
        await Task.Delay(300);
        Check("closed again: hidden", !aClosed() && !a.IsVisible);
        run.End();
        await Task.Delay(2500);
        Check("run ended while hidden: closed for good", aClosed());
        Check("run ended while hidden: never stopped", run.Stopped == 0);

        // a run left off-screen by opening another session
        var b = Make(out var bClosed);
        var off = new QaRunView(Session("labclose off screen"), b);
        b.ShowViewForQa(off);
        var other = Session("labclose other");
        other.Status = LabStatus.Done;
        LabStore.Save(other);
        b.OpenSessionForQa(other);
        await Task.Delay(300);
        b.Close();
        await Task.Delay(300);
        Check("closed with a run off-screen: hidden", !bClosed() && !b.IsVisible);
        off.End();
        await Task.Delay(2500);
        Check("off-screen run ended: closed for good", bClosed());
        Check("off-screen run: never stopped", off.Stopped == 0);

        // nothing running
        var c = Make(out var cClosed);
        c.ShowViewForQa(new QaRunView(Session("labclose idle"), c, running: false));
        await Task.Delay(300);
        c.Close();
        await Task.Delay(100);
        Check("closed with nothing running: closed at once", cClosed());

        await File.WriteAllTextAsync(Path.Combine(dir, "labclose.txt"), log.ToString());
    }

    /// A lab screen whose run only says it runs, until End; Stop counts the times a run under way was stopped.
    private sealed class QaRunView : LabView
    {
        private bool running;

        public QaRunView(LabSession session, ILabHost host, bool running = true) : base(session, host)
        {
            this.running = running;
            Children.Add(new TextBlock { Text = session.Title, Margin = new Thickness(32) });
        }

        public int Stopped { get; private set; }

        public override bool Busy => running;

        public void End()
        {
            running = false;
            Session.Status = LabStatus.Done;
            Host.Saved(Session);
        }

        public override void Stop()
        {
            if (!running) return;
            running = false;
            Stopped++;
        }

        public override Task<string?> FollowUp(string text, IReadOnlyList<string> files, CancellationToken ct) => Task.FromResult<string?>(null);
    }
}
