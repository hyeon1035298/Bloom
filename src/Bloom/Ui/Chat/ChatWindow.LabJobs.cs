using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Bloom.App;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// The window as the lab's page (IStudioOwner) and the jobs' screens (ILabHost) see it: the jobs listed, what a job's
/// 더보기 has, a job saved, and the card and dot for a run that ended unseen.
internal sealed partial class ChatWindow : ILabHost, IStudioOwner
{
    private bool LabBusy(LabSession s) => labRunning.ContainsKey(s.Id) || (labView?.Session.Id == s.Id && labView.Busy) || s.Status == LabStatus.Running;

    /// A job's ⋯ (the top line, its picture's right-click): 이름 바꾸기, 삭제 (asked once more).
    private List<ActionItem> LabActions(LabSession s, FrameworkElement? anchor) => new()
    {
        new() { Title = Tr("이름 바꾸기", "Rename"), Glyph = Rename, Run = () => studio?.Rename(s) },
        new() { Title = "" },
        new()
        {
            Title = Tr("삭제", "Delete"),
            Glyph = G.Delete,
            Danger = true,
            Run = () => Dispatcher.BeginInvoke(() => menu.Open(new List<ActionItem>
            {
                new() { Title = Tr($"‘{LabHomeBlocks.Title(s)}’ 삭제", $"Delete ‘{LabHomeBlocks.Title(s)}’"), Glyph = G.Delete, Danger = true, Run = () => DeleteSession(s) },
                new() { Title = Tr("취소", "Cancel"), Glyph = G.Close },
            }, anchor)),
        },
    };

    /// A job and its files go (its run stops first); when it was the one on screen, 새 작업 takes its place.
    private void DeleteSession(LabSession s)
    {
        if (labRunning.Remove(s.Id, out var running)) running.Dispose();
        bool shown = labView?.Session.Id == s.Id, home = studio is { AtHome: true };
        if (shown && labView is { } v)
        {
            labView = null;
            labCts?.Cancel();
            studio?.Leave();
            v.Dispose();
        }
        LabStore.Delete(s);
        if (shown && labSide && !home) NewExperiment();
    }

    /// When each run seen running (ILabHost.Saved) started, by session.
    private readonly Dictionary<string, DateTime> labRunsSince = new();

    /// The job is on screen in a window in front.
    private bool LabSeen(LabSession s) => labSide && IsVisible && IsActive && WindowState != WindowState.Minimized && studio is { AtHome: false } && labView?.Session.Id == s.Id;

    /// A run that ended done or failed unseen is marked for the dot on its picture, and while the window isn't in front
    /// (hidden by HideWhileLabWorks, down, or behind another window) gets a card (Notices.LabEnded) whose click opens
    /// the job; one stopped by hand gets neither. Before the session is saved: the mark goes with it.
    private void LabEnded(LabSession s)
    {
        if (s.Status == LabStatus.Running)
        {
            labRunsSince.TryAdd(s.Id, DateTime.UtcNow);
            return;
        }
        if (!labRunsSince.Remove(s.Id, out var since) || s.Status is not (LabStatus.Done or LabStatus.Failed)) return;
        if (!LabSeen(s)) s.Unseen = true;
        if (IsVisible && IsActive && WindowState != WindowState.Minimized) return;
        string id = s.Id;
        Notices.LabEnded(s.Status == LabStatus.Done, LabHomeBlocks.Title(s), s.Error, DateTime.UtcNow - since, () =>
        {
            if (LabStore.All().FirstOrDefault(x => x.Id == id) is { } saved) host.OpenExperiment(saved);
        });
    }

    /// The job on screen is looked at now: its dot goes.
    private void LabLooked()
    {
        if (labView?.Session is not { Unseen: true } s || !LabSeen(s)) return;
        s.Unseen = null;
        LabStore.Save(s);
    }

    // ── ILabHost ────────────────────────────────────────────────────────────────────────────────
    Window ILabHost.Owner => this;

    PickerMenu ILabHost.Picker => picker;

    void ILabHost.Toast(string text) => ShowToast(text);

    void ILabHost.Saved(LabSession session)
    {
        if (!LabStore.Deleted(session)) LabEnded(session); // a deleted job's end is no news
        LabStore.Save(session); // LabStore.ListingChanged draws the lists again
        if (labView?.Session.Id == session.Id) studio?.PaintBar();
        else LetEnded(session.Id);
    }

    /// A screen left while it ran goes once nothing runs on it: the job is opened again from its saved session.
    private void LetEnded(string id)
    {
        if (!labRunning.TryGetValue(id, out var off) || off.Busy) return;
        labRunning.Remove(id);
        off.Dispose();
        if (labSide) studio?.PaintRail();
    }

    void ILabHost.Relayout(LabView view)
    {
        if (!ReferenceEquals(view, labView)) return;
        studio?.Parts();
        studio?.PaintRail();
    }

    void ILabHost.Open(string path) => ChatView.OpenMade(path);

    // ── IStudioOwner ────────────────────────────────────────────────────────────────────────────
    IReadOnlyList<LabSession> IStudioOwner.Jobs => labSessions.Where(s => !LabStore.Untouched(s)).ToList();

    bool IStudioOwner.Runs(LabSession s) => LabBusy(s);

    bool IStudioOwner.Working => labCts is not null || labView?.Busy == true;

    bool IStudioOwner.Asking => labCts is not null;

    IReadOnlyList<FrameworkElement> IStudioOwner.MoreTools(LabView v) => LabBoardKey(v) is { } key ? [key] : [];

    void IStudioOwner.BackToChats() => SetSide(false);

    void IStudioOwner.NewJob(LabKind? kind, IReadOnlyList<string>? files, string? address) => NewExperiment(kind, files, address);

    void IStudioOwner.OpenJob(LabSession s) => OpenSession(s);

    void IStudioOwner.ShowJobs(bool search) => studio?.ShowHome(search);

    List<ActionItem> IStudioOwner.JobActions(LabSession s, FrameworkElement? anchor) => LabActions(s, anchor);

    void IStudioOwner.Rename(LabSession s, string name)
    {
        // the lists have copies read from the disk: a job with a screen is renamed in the screen's own session
        var live = labView?.Session.Id == s.Id ? labView.Session : labRunning.GetValueOrDefault(s.Id)?.Session ?? s;
        live.Title = name;
        ((ILabHost)this).Saved(live);
    }

    void IStudioOwner.Send(string text) => LabSend(text);

    void IStudioOwner.StopWork() => LabStop();

    void IStudioOwner.PickFiles() => LabPickFiles();

    List<string> IStudioOwner.Waiting => labFiles;

    PopupMenu IStudioOwner.Menu => menu;
}
