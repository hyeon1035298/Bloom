using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The note chosen in the launcher's 메모, beside its list: when it was kept and its steps over the text, which is written in
/// place (MdPane). What is typed is kept at once; a note left without a word goes.
internal sealed class NotePage : DockPanel
{
    private readonly DockPanel head = new() { Margin = new Thickness(LauncherSpace.Side, 10, 14, 2) };
    private readonly TextBlock saved = Theme.T("", 12, Theme.P.TextFaint);
    private readonly Border look = new(); // the note's 보기 / 편집
    private readonly SmoothBorder star;
    private MdPane? pane;

    /// The note in it; null: none.
    public Note? Shown { get; private set; }

    /// The keyboard is in its text.
    public bool Writes => pane?.IsKeyboardFocusWithin == true;
    public event Action? WritesChanged;

    /// The note being written: the list keeps it, whatever is searched for.
    public string? Written => Writes ? Shown?.Id : null;

    /// The change the notes tell of now is what is being typed here.
    public bool Typing { get; private set; }

    /// `undo`: a note deleted here, what to say and the way back.
    public NotePage(Action<string, Action> undo)
    {
        star = ToolUi.Button(G.Star, "", () =>
        {
            if (Shown is { } note) Notes.SetPinned(note, !note.Pinned);
        });
        var delete = ToolUi.Button(G.Delete, Tr("휴지통으로 보내기", "Move to Recycle Bin"), () =>
        {
            if (Shown is { } note) NotesTool.Delete(note, undo);
        });
        var steps = new StackPanel { Orientation = Orientation.Horizontal, Children = { look, star, delete } };
        SetDock(steps, Dock.Right);
        head.Children.Add(steps);
        head.Children.Add(saved);
        SetDock(head, Dock.Top);
        Children.Add(head);
        Put(null);
    }

    /// `note` in it; the one already there stays as it is, its caret and all.
    public void Show(Note? note)
    {
        if (note?.Id == Shown?.Id) return;
        var left = Shown;
        Put(note);
        if (left is not null && left.Text.Trim().Length == 0 && Notes.Find(left.Id) is not null) Notes.Delete(left);
    }

    /// After a change to the notes: read again they are other objects, and the text may have been written elsewhere (the AI,
    /// a window of 메모).
    public void Follow()
    {
        if (Shown is not { } was) return;
        Shown = Notes.Find(was.Id);
        if (Shown is not { } now)
        {
            Put(null);
            return;
        }
        if (pane!.Text != now.Text) pane.Text = now.Text;
        Dress(now);
    }

    /// The keyboard to the text.
    public void Write()
    {
        if (pane is null) return;
        pane.InView = false;
        pane.KeyTarget.Focus();
    }

    /// Its note goes on elsewhere, an empty one too: nothing is open here any more.
    public string? HandOver()
    {
        string? id = Shown?.Id;
        Put(null);
        return id;
    }

    private void Put(Note? note)
    {
        Shown = note;
        look.Child = null;
        if (pane is not null) Children.Remove(pane);
        pane = null;
        head.Visibility = note is null ? Visibility.Collapsed : Visibility.Visible;
        if (note is null) return;
        var made = new MdPane(note.Text, false, null, false, false) { Margin = new Thickness(10, 0, 8, 8) };
        made.OpenLink = url => DocWindow.FollowLink(url, null, made); // a note has no folder: absolute links only
        made.Edited += Typed;
        made.IsKeyboardFocusWithinChanged += (_, _) => WritesChanged?.Invoke();
        AutomationProperties.SetName(made.KeyTarget, Tr("메모", "Notes"));
        look.Child = made.ToggleButton;
        Children.Add(pane = made);
        Dress(note);
    }

    private void Typed()
    {
        if (Shown is not { } note || pane is null) return;
        Typing = true;
        try
        {
            Notes.SetText(note, pane.Text);
        }
        finally
        {
            Typing = false;
        }
        saved.Text = Tr("저장됨", "Saved");
    }

    private void Dress(Note note)
    {
        string kept = ToolUi.Ago(note.UpdatedAt);
        saved.Text = Tr($"자동 저장, {kept}", $"Auto-saved, {kept}");
        var sign = (TextBlock)star.Child;
        sign.Text = (note.Pinned ? G.StarFill : G.Star).ToString();
        sign.Foreground = note.Pinned ? Theme.P.Text : Theme.P.TextDim;
        star.ToolTip = note.Pinned ? Tr("고정 해제", "Unpin") : Tr("맨 위에 고정", "Pin to top");
    }
}
