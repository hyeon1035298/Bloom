using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Bloom.App;
using Bloom.Core;
using Bloom.Lab;

namespace Bloom.Ui;

/// The chat window's lab side (디자인 실험실, while Settings.LabOn): its line at the head of the side lays the lab's page
/// (LabStudio) over the whole window, and the page's 대화로 takes it away. The window keeps the jobs and their screens:
/// 새 작업 makes a session at once (its screen needs a folder for what goes in), which is deleted again when it is left
/// with nothing in it. A screen whose run goes on keeps running when another is opened until it ends; closing the
/// window while one runs only hides it (HideWhileLabWorks). What the page asks of the window is in ChatWindow.LabJobs,
/// what is sent to the AI in ChatWindow.LabComposer.
internal sealed partial class ChatWindow
{
    private bool labSide, labSwept;
    private LabKind? labKind;
    private LabStudio? studio;
    private LabView? labView;
    private List<LabSession> labSessions = new();
    private readonly Dictionary<string, LabView> labRunning = new();

    /// How far over the window's foot a notice stands: over the chat's composer, over the lab's ask line and answer.
    private const double ToastRise = 10, LabToastRise = 122;

    /// The window turns to the lab or back to the conversations. The screen shown on the lab side stays while the
    /// conversations show, and comes back with the lab; `show` false: the caller shows the screen it wants.
    private void SetSide(bool lab, bool show = true)
    {
        if (lab && !Settings.Current.LabOn) lab = false;
        if (lab == labSide) return;
        if (selecting) EndSelect();
        labSide = lab;
        ShowFind(false);
        FrameLab();
        if (lab)
        {
            LoadLab();
            if (labView is { } kept && show)
            {
                studio!.Show(kept);
                LabLooked();
            }
            else if (show) NewExperiment();
        }
        Header();
        BuildList();
        PaintRail();
        if (!lab) input.Focus();
    }

    /// The window's parts for the side shown: the lab's page over all of it, with the window's own buttons on the page's
    /// top line, or the list and the conversation.
    private void FrameLab()
    {
        if (labSide && studio is null)
        {
            studio = new LabStudio(this);
            Grid.SetRowSpan(studio, main.RowDefinitions.Count);
            main.Children.Add(studio);
            Panel.SetZIndex(toastCard, 1);
            Activated += (_, _) => LabLooked();
        }
        var chats = labSide ? Visibility.Collapsed : Visibility.Visible;
        foreach (var part in main.Children.OfType<FrameworkElement>())
            if (Grid.GetRow(part) < Grid.GetRow(chat) && !ReferenceEquals(part, studio)) part.Visibility = chats; // the conversation's bar and its line
        chat.Visibility = composerCard.Visibility = sidePanel.Visibility = chats; // the new chat's page is PaintPage's
        DressPage();
        FitSide(root.ActualWidth);
        if (studio is null) return;
        if (!labSide) studio.Rest(); // while it can still be drawn: a hidden page keeps what it last drew
        studio.Visibility = labSide ? Visibility.Visible : Visibility.Collapsed;
        toastCard.Margin = new Thickness(0, 0, 0, labSide ? LabToastRise : ToastRise);
        PlaceCaption();
    }

    /// The one set of window buttons stays at the top right, whichever column reaches that edge.
    private void PlaceCaption()
    {
        studio?.Bar.Take(null);
        Panel end = detail.Visibility == Visibility.Visible ? detail.Caption : threadBar;
        if (chrome.Buttons.Parent is Panel before)
        {
            if (!labSide && before == end) return;
            before.Children.Remove(chrome.Buttons);
        }
        if (labSide && studio is not null) studio.Bar.Take(chrome.Buttons);
        else end.Children.Add(chrome.Buttons);
    }

    /// The launcher's 디자인 실험실 command: the lab side, as it was left.
    public void ShowLab() => SetSide(true);

    /// 새 작업 (its key, Ctrl+N, a tool, Bloom Lens, a home block): a fresh session of the kind (the one used last);
    /// `files` go to it as a drop would (a Lens capture), `address` into Extract Taste's address box.
    public void NewExperiment(LabKind? kind = null, IReadOnlyList<string>? files = null, string? address = null)
    {
        if (!Settings.Current.LabOn) return;
        if (!labSide) SetSide(true, show: false);
        LeaveView();
        var made = kind ?? labKind ?? labSessions.FirstOrDefault(s => !LabStore.Untouched(s))?.Kind ?? LabKind.ImagePrompt;
        ShowView(LabViews.Create(LabStore.New(made), this));
        if (files is { Count: > 0 }) LabTake(files);
        if (address is not null && labView?.AcceptAddress(address) == false) ShowToast(Tr("이 화면에서는 쓸 수 없는 주소입니다.", "This address can't be used here."));
    }

    /// A home block's listed job: its screen as it was left.
    public void OpenExperiment(LabSession s)
    {
        if (!Settings.Current.LabOn) return;
        OpenSession(s);
    }

    /// A listed job: its screen as it was left.
    private void OpenSession(LabSession s)
    {
        if (!labSide) SetSide(true, show: false);
        if (labView is { } same && same.Session.Id == s.Id)
        {
            studio!.Show(same);
            LabLooked();
            return;
        }
        LeaveView();
        ShowView(labRunning.Remove(s.Id, out var running) ? running : LabViews.Create(s, this));
    }

    private void ShowView(LabView view)
    {
        labView = view;
        labKind = view.Session.Kind;
        labFiles.Clear();
        studio!.Show(view);
        LabLooked();
    }

    /// The screen shown goes: one still running is kept (its run goes on), any other is let go; a session left with
    /// nothing in it is deleted. A question asked from the ask line is stopped.
    private void LeaveView()
    {
        if (labView is not { } v) return;
        labView = null;
        labCts?.Cancel();
        studio?.Leave();
        if (v.Busy) labRunning[v.Session.Id] = v;
        else v.Dispose();
        if (LabStore.Untouched(v.Session)) LabStore.Delete(v.Session);
    }

    /// The window closes for good (nothing runs, or Bloom quits): every screen stops (their sessions are saved as
    /// stopped), a 새 작업 with nothing in it goes.
    private void CloseLab()
    {
        LeaveView();
        foreach (var v in labRunning.Values) v.Dispose();
        labRunning.Clear();
        studio?.Let();
    }

    /// A job runs (on screen or left running off it) or the AI is answering the ask line.
    private bool LabWorking => labCts is not null || labView?.Busy == true || labRunning.Values.Any(v => v.Busy);

    /// Ticks while the window is hidden by HideWhileLabWorks: it closes for good once nothing runs.
    private DispatcherTimer? labHiddenWatch;

    /// The window closing (✕, Alt+F4) while a job runs only hides it: the run goes on and saves its result, the window
    /// comes back as it was left (Reopen), and once nothing runs any more it closes for good. Quitting Bloom still
    /// stops the runs (CloseLab).
    private void HideWhileLabWorks(CancelEventArgs e)
    {
        if (host.Quitting || !LabWorking) return;
        e.Cancel = true;
        labView?.Stage?.Canvas.Rest(); // while it can still be drawn: a hidden page keeps what it last drew
        Hide();
        if (labHiddenWatch is null)
        {
            labHiddenWatch = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            labHiddenWatch.Tick += (_, _) =>
            {
                if (LabWorking) return;
                labHiddenWatch.Stop();
                Close();
            };
        }
        labHiddenWatch.Start();
    }

    /// Opened again (Host) while hidden by HideWhileLabWorks: it shows as it was left.
    public void Reopen()
    {
        if (labHiddenWatch is not { IsEnabled: true } watch) return;
        watch.Stop();
        if (labSide && studio is { AtHome: false }) labView?.Stage?.Canvas.Wake();
        Show();
    }

    // ── the saved jobs ──────────────────────────────────────────────────────────────────────────

    /// The sessions as on disk; the first time this window shows them, sessions left empty by a run that ended (a
    /// crash during 새 작업) are deleted.
    private void LoadLab()
    {
        labSessions = LabStore.All().ToList();
        if (labSwept) return;
        labSwept = true;
        var empty = labSessions.Where(s => LabStore.Untouched(s) && s.Id != labView?.Session.Id).ToList();
        foreach (var s in empty) LabStore.Delete(s);
    }

    private void OnLabChanged(string? saved)
    {
        if (Dispatcher.HasShutdownStarted) return;
        bool gone = labView is { } shown && !Directory.Exists(shown.Session.Folder);
        if (gone)
        {
            // deleted elsewhere (설정 > 데이터 > 실험실 기록): nothing left to show
            var v = labView!;
            labView = null;
            studio?.Leave();
            v.Dispose();
        }
        foreach (var off in labRunning.Where(x => !Directory.Exists(x.Value.Session.Folder)).ToList())
        {
            labRunning.Remove(off.Key);
            off.Value.Dispose();
        }
        if (!labSide) return;
        LabStore.Refresh(labSessions, saved);
        if (gone) NewExperiment();
        else studio?.PaintRail();
    }

    /// 디자인 실험실 switched off or on in the settings (a save may come from any thread): its line shows or goes, and the
    /// lab side with it.
    private void OnSettingsSaved()
    {
        if (Dispatcher.HasShutdownStarted) return;
        Dispatcher.BeginInvoke(() =>
        {
            if (!Settings.Current.LabOn && labSide) SetSide(false);
            else PaintSideLines();
            detail.RefreshUsage();
        });
    }

    // ── the keys, and what is dropped ───────────────────────────────────────────────────────────

    /// The lab side's keys: Ctrl+N 새 작업, Ctrl+O files for the screen, Ctrl+F 모두 보기's search, Ctrl+. stops what
    /// runs, as Esc does, which also closes what is open over the job, Ctrl+V hands copied files, a picture or an address to
    /// the screen (copied text stays a text field's paste).
    private bool LabKey(Key key, bool ctrl)
    {
        bool typing = Keyboard.FocusedElement is TextBox;
        switch (key)
        {
            case Key.N when ctrl:
                NewExperiment();
                return true;
            case Key.O when ctrl:
                LabPickFiles();
                return true;
            case Key.Escape when typing && !studio!.AskFocused && !studio.AtHome:
                return false; // a value or a name being typed is put back by its field
            case Key.Escape or Key.OemPeriod when (key == Key.Escape || ctrl) && (labCts is not null || labView?.Busy == true) && !studio!.AtHome:
                LabStop();
                return true;
            case Key.V when ctrl && !(typing && ClipboardHasText()) && ChatAttach.FromClipboard() is { } pasted:
                LabTake(pasted);
                return true;
            case Key.V when ctrl && !typing && LabAddress() is { } address:
                if (studio!.AtHome || labView?.AcceptAddress(address) != true) NewExperiment(LabKind.Taste, null, address);
                return true;
            default:
                return studio!.OnKey(key, ctrl);
        }
    }

    /// Text on the clipboard goes into the field being typed in; files or a picture (which a field can't take) go to the
    /// screen even from a field.
    private static bool ClipboardHasText()
    {
        try
        {
            return Clipboard.ContainsText();
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return false;
        }
    }

    /// The web address on the clipboard, for Extract Taste.
    private static string? LabAddress()
    {
        try
        {
            return Clipboard.ContainsText() ? LabHomeBlocks.Address(Clipboard.GetText()) : null;
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }

    /// Files dropped, pasted or picked: on 모두 보기 a new job takes them; else the screen first (a reference, a
    /// capture), and what it does not take waits at the ask line for the next words.
    private bool LabTake(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0) return false;
        if (studio is { AtHome: true })
        {
            var kinds = Enum.GetValues<LabKind>().Where(k => LabHomeBlocks.Takes(k, paths)).ToList();
            if (kinds.Count > 0) NewExperiment(labKind is { } last && kinds.Contains(last) ? last : kinds[0], paths);
            else ShowToast(NotTaken);
            return kinds.Count > 0;
        }
        if (labView is not { } v) return false;
        if (v.Accept(paths)) return true;
        if (v.FollowUpHint is null)
        {
            ShowToast(NotTaken);
            return false;
        }
        int skipped = ChatAttach.Add(labFiles, paths);
        if (skipped > 0) ShowToast(ChatAttach.Skipped(skipped));
        studio?.ShowFiles();
        studio?.FocusAsk();
        return skipped < paths.Count;
    }

    private static string NotTaken => Tr("이 화면에 넣을 수 없는 파일입니다", "These files cannot be used here");

    private void LabPickFiles()
    {
        if (ChatAttach.Pick(this) is { } picked) LabTake(picked);
    }

    // ── QA ──────────────────────────────────────────────────────────────────────────────────────
    internal void OpenSessionForQa(LabSession s) => OpenSession(s);

    /// A screen made by the QA (a run that only says it runs) shown as a listed session's would be.
    internal void ShowViewForQa(LabView view)
    {
        if (!labSide) SetSide(true, show: false);
        LeaveView();
        ShowView(view);
    }

    internal LabStudio StudioForQa => studio!;

    internal LabView? LabViewForQa => labView;

    /// The job's 작업 기록 opened or closed; every ended step of it opened.
    internal void ToggleLabChatForQa() => studio!.ToggleHistory();

    internal void OpenLabStepsForQa() => studio!.HistoryForQa.OpenAllForQa();

    /// The top line's tools as they read.
    internal IEnumerable<string> LabBarForQa => studio!.Bar.Tools;

    internal void CaptureLabMenuForQa(LabSession s, string file)
    {
        menu.Open(LabActions(s, studio!.Bar), studio.Bar);
        menu.Capture(file);
        menu.Close();
    }
}
