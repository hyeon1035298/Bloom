using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.Board.App;
using Bloom.Board.Core;

namespace Bloom.Ui.Board;

/// The text box floating over the board: a sticky or Markdown card's text edited in place, or a pin comment in a small
/// popover. It sits in the same box as the board surface, aligned top-left, and places itself by the viewport.
/// Ctrl+Enter or the focus going elsewhere keeps the text; Esc drops it.
internal sealed class BoardInlineEditor : Border, IStyled
{
    private const double CardHeader = 26;
    private const double MinEditorWidth = 180;
    private const double MinEditorHeight = 84;
    private const double CommentWidth = 280;

    private readonly BoardUiState state;
    private readonly TranslateTransform offset = new();
    private readonly TextBox box;
    private readonly TextBlock author;
    private readonly TextBlock hint;
    private readonly DockPanel commentBar;
    private readonly SmoothBorder resolveButton;
    private readonly TextBlock resolveLabel;
    private readonly BoardHostLease hostLease;

    // what is being edited: a card (itemId) or a comment (a copy of it as it was when opened)
    private string? itemId;
    private BoardItemKind itemKind;
    private BoardPinComment? comment;
    private bool commentStored;
    private bool resolved;
    private string original = "";

    public BoardInlineEditor(BoardUiState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        this.state = state;
        hostLease = new BoardHostLease(state);
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        RenderTransform = offset;
        BorderThickness = new Thickness(1.5);
        Padding = new Thickness(10, 8, 10, 8);
        Visibility = Visibility.Collapsed;

        author = Theme.T("", 12, Theme.P.Text, Theme.Semi);
        author.Margin = new Thickness(0, 0, 0, 6);
        box = new TextBox
        {
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            FontFamily = Theme.Sans,
            FontSize = 13,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            SelectionOpacity = 1,
            MaxLength = BoardMcpBackend.MaxText,
            Template = Launcher.BareTextBox(),
        };
        AutomationProperties.SetName(box, Tr("내용 편집", "Edit text"));
        box.TextChanged += (_, _) => HoldLease();
        hint = Theme.T(Tr("Ctrl+Enter 저장, Esc 취소", "Ctrl+Enter to save, Esc to cancel"), 11, Theme.P.TextFaint);
        hint.Margin = new Thickness(0, 4, 0, 0);

        resolveLabel = Theme.Label("", 13, Theme.P.Text, Theme.Medium, inBorder: true);
        resolveButton = new SmoothBorder
        {
            Height = 32,
            Padding = new Thickness(12, 0, 12, 0),
            Role = () => Radii.Control(8, 32),
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand,
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = resolveLabel,
        };
        resolveButton.MouseLeftButtonUp += (_, e) =>
        {
            resolved = !resolved;
            PaintResolve();
            e.Handled = true;
        };
        var save = ActionButton.Make(Tr("저장", "Save"), true, CommitAndClose);
        var delete = ActionButton.Make(Tr("삭제", "Delete"), false, DeleteComment);
        commentBar = new DockPanel { Margin = new Thickness(0, 8, 0, 0), LastChildFill = true };
        DockPanel.SetDock(save, Dock.Right);
        DockPanel.SetDock(delete, Dock.Right);
        commentBar.Children.Add(save);
        commentBar.Children.Add(delete);
        commentBar.Children.Add(resolveButton);

        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(box, 1);
        Grid.SetRow(hint, 2);
        Grid.SetRow(commentBar, 2);
        layout.Children.Add(author);
        layout.Children.Add(box);
        layout.Children.Add(hint);
        layout.Children.Add(commentBar);
        Child = layout;

        IsKeyboardFocusWithinChanged += (_, e) =>
        {
            // looked at once the focus has landed where it is going
            if (e.NewValue is false && IsEditing) Dispatcher.BeginInvoke(CommitIfFocusLeft, DispatcherPriority.Input);
        };
        // a click or the wheel inside the editor is not the board's
        MouseDown += (_, e) => e.Handled = true;
        MouseWheel += (_, e) => e.Handled = true;
        Restyle();
    }

    public bool IsEditing => itemId is not null || comment is not null;

    /// Opens over a sticky or Markdown card; other kinds have no text to edit here. What was open is kept first.
    public void BeginEditItem(BoardItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.Kind is not (BoardItemKind.Sticky or BoardItemKind.Markdown)) return;
        if (itemId == item.Id)
        {
            FocusText();
            return;
        }
        CommitAndClose();
        if (state.FindLiveItem(item.Id) is not { } live) return;
        itemId = live.Id;
        itemKind = live.Kind;
        original = Normalize(live.Kind == BoardItemKind.Sticky ? live.Sticky?.Text : live.Markdown?.Text);
        Open();
    }

    /// Opens the popover of a pin comment; one not on the board yet is added when it is saved with words in it.
    public void BeginEditComment(BoardPinComment comment)
    {
        ArgumentNullException.ThrowIfNull(comment);
        if (this.comment?.Id == comment.Id)
        {
            FocusText();
            return;
        }
        CommitAndClose();
        var stored = FindComment(comment.Id);
        var copy = Copy(stored ?? comment);
        this.comment = copy;
        commentStored = stored is not null;
        resolved = copy.Resolved;
        original = Normalize(copy.Text);
        string name = string.IsNullOrWhiteSpace(copy.Author) ? state.LocalNick : copy.Author;
        author.Text = copy.CreatedAt > 0
            ? name + "  " + ToolUi.Ago(DateTimeOffset.FromUnixTimeMilliseconds(copy.CreatedAt).LocalDateTime)
            : name;
        Open();
    }

    /// Puts the editor where its card or pin is now; closes it when that has been deleted meanwhile.
    public void SyncPosition()
    {
        var viewport = state.Viewport;
        if (itemId is not null)
        {
            if (state.FindLiveItem(itemId) is not { } live)
            {
                Close();
                return;
            }
            var screen = viewport.WorldToScreen(new Rect(live.X, live.Y + CardHeader, Math.Max(40, live.W), Math.Max(14, live.H - CardHeader)));
            Width = Math.Max(MinEditorWidth, screen.Width);
            Height = Math.Max(MinEditorHeight, screen.Height);
            box.FontSize = Math.Clamp((live.Kind == BoardItemKind.Sticky ? 13.5 : 12.5) * viewport.Zoom, 12, 32);
            MoveTo(screen.X, screen.Y);
            return;
        }
        if (comment is null) return;
        if (commentStored && FindComment(comment.Id) is null)
        {
            Close();
            return;
        }
        Width = CommentWidth;
        Height = double.NaN;
        box.FontSize = 13;
        var pin = viewport.WorldToScreen(new Point(comment.X, comment.Y));
        double x = pin.X + (34 * viewport.Zoom), y = pin.Y - (26 * viewport.Zoom);
        if (Parent is FrameworkElement { ActualWidth: > 0, ActualHeight: > 0 } host)
        {
            double tall = ActualHeight > 0 ? ActualHeight : 160;
            x = Math.Clamp(x, 8, Math.Max(8, host.ActualWidth - CommentWidth - 8));
            y = Math.Clamp(y, 8, Math.Max(8, host.ActualHeight - tall - 8));
        }
        MoveTo(x, y);
    }

    /// Keeps what was typed and closes. Nothing is written when nothing changed.
    public void CommitAndClose()
    {
        if (!IsEditing) return;
        string text = Normalize(box.Text);
        string before = original;
        string? card = itemId;
        var kind = itemKind;
        var pin = comment;
        bool stored = commentStored, done = resolved;
        Close();
        if (card is not null) SaveCard(card, kind, before, text);
        else if (pin is not null) SaveComment(pin, stored, before, text, done);
    }

    public void Restyle()
    {
        var colors = BoardCanvasColors.FromTheme();
        Color bg = colors.CardBg, ink = colors.Text;
        if (itemId is not null && itemKind == BoardItemKind.Sticky)
        {
            // the note stays its own colour while it is written on
            var tones = BoardPaintKit.StickyTones(state.FindLiveItem(itemId)?.Sticky?.ColorSlot ?? StickyColor.Amber, colors.Dark);
            bg = tones.Bg;
            ink = tones.Ink;
        }
        Background = BoardPaintKit.Fill(bg);
        BorderBrush = BoardPaintKit.Fill(colors.SelectionStroke);
        CornerRadius = Radii.Card(10);
        box.Foreground = BoardPaintKit.Fill(ink);
        box.CaretBrush = BoardPaintKit.Fill(ink);
        box.SelectionBrush = Theme.P.Selection;
        author.Foreground = BoardPaintKit.Fill(ink);
        hint.Foreground = BoardPaintKit.Fill(BoardPaintKit.Readable(colors.TextFaint, bg));
        PaintResolve();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        // Ctrl+Enter counts while a Korean syllable is still being composed; Esc then only ends the composition
        var key = e.Key == Key.ImeProcessed ? e.ImeProcessedKey : e.Key;
        if (e.Key == Key.Escape)
        {
            Cancel();
            e.Handled = true;
        }
        else if (key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            CommitAndClose();
            e.Handled = true;
        }
        else base.OnPreviewKeyDown(e);
    }

    private void Open()
    {
        bool pinned = comment is not null;
        box.Text = original;
        box.MinHeight = pinned ? 64 : 24;
        box.MaxHeight = pinned ? 180 : double.PositiveInfinity;
        author.Visibility = pinned ? Visibility.Visible : Visibility.Collapsed;
        commentBar.Visibility = pinned ? Visibility.Visible : Visibility.Collapsed;
        hint.Visibility = pinned ? Visibility.Collapsed : Visibility.Visible;
        Visibility = Visibility.Visible;
        Restyle();
        SyncPosition();
        FocusText();
        HoldLease();
    }

    /// A Markdown card being written here is the host's while it is open (a shared board's guests see that).
    private void HoldLease()
    {
        if (itemId is not { } id || itemKind != BoardItemKind.Markdown) return;
        hostLease.Hold(id, () => itemId == id);
    }

    private void Close()
    {
        hostLease.Release();
        bool focused = IsKeyboardFocusWithin;
        itemId = null;
        comment = null;
        commentStored = false;
        original = "";
        Visibility = Visibility.Collapsed;
        // the keys go back to the window, not to a box no one sees
        if (focused && Window.GetWindow(this) is { } window) Keyboard.Focus(window);
    }

    /// Drops what was typed and closes (Esc).
    public void Cancel()
    {
        if (!IsEditing) return;
        var pin = comment;
        bool neverWritten = commentStored && string.IsNullOrWhiteSpace(original);
        Close();
        if (pin is not null && neverWritten) Remove(pin.Id); // a new pin given up on leaves no empty marker
    }

    private void DeleteComment()
    {
        if (comment is not { } pin) return;
        bool stored = commentStored;
        Close();
        if (stored) Remove(pin.Id);
    }

    private void SaveCard(string id, BoardItemKind kind, string before, string text)
    {
        if (text == before || state.FindLiveItem(id) is null) return;
        string field = kind == BoardItemKind.Sticky ? "sticky.text" : "markdown.text";
        state.ApplyOps([state.Session.Ops.SetField(id, field, text, BoardOpFactory.NewBatchId())]);
    }

    private void SaveComment(BoardPinComment pin, bool stored, string before, string text, bool done)
    {
        bool blank = string.IsNullOrWhiteSpace(text);
        string batch = BoardOpFactory.NewBatchId();
        if (!stored)
        {
            if (blank) return;
            pin.Text = text;
            pin.Resolved = done;
            state.ApplyOps([state.Session.Ops.UpsertComment(pin, batch)]);
            return;
        }
        if (FindComment(pin.Id) is null) return;
        if (blank && string.IsNullOrWhiteSpace(before))
        {
            Remove(pin.Id);
            return;
        }
        var ops = new List<BoardOp>(2);
        if (!blank && text != before) ops.Add(state.Session.Ops.SetField(pin.Id, "text", text, batch));
        if (done != pin.Resolved) ops.Add(state.Session.Ops.SetField(pin.Id, "resolved", done, batch));
        state.ApplyOps(ops);
    }

    private void Remove(string commentId)
    {
        if (FindComment(commentId) is null) return;
        state.ApplyOps([state.Session.Ops.Delete(BoardEntityKind.Comment, commentId, BoardOpFactory.NewBatchId())]);
        if (state.SelectedCommentId == commentId) state.ClearSelection();
    }

    private BoardPinComment? FindComment(string id) => state.Doc.Comments.Find(c => c.Id == id);

    private void CommitIfFocusLeft()
    {
        // no element: the window itself was left, and the text waits; a menu: the box's own cut, copy and paste
        if (!IsEditing || IsKeyboardFocusWithin || Keyboard.FocusedElement is null or System.Windows.Controls.ContextMenu or MenuItem) return;
        CommitAndClose();
    }

    private void FocusText() => Dispatcher.BeginInvoke(
        () =>
        {
            if (!IsEditing) return;
            Keyboard.Focus(box);
            box.CaretIndex = box.Text.Length;
        },
        DispatcherPriority.Input);

    private void MoveTo(double x, double y)
    {
        offset.X = Math.Round(x);
        offset.Y = Math.Round(y);
    }

    private void PaintResolve()
    {
        var colors = BoardCanvasColors.FromTheme();
        var bg = resolved ? BoardPaintKit.Mix(colors.CardBg, colors.Ok, 0.2) : BoardPaintKit.Mix(colors.CardBg, colors.Text, 0.08);
        resolveButton.Background = BoardPaintKit.Fill(bg);
        resolveButton.BorderBrush = BoardPaintKit.Fill(resolved ? colors.Ok : colors.CardBorder);
        resolveLabel.Text = resolved ? "✓ " + Tr("해결됨", "Resolved") : Tr("해결됨", "Resolved");
        resolveLabel.Foreground = BoardPaintKit.Fill(BoardPaintKit.Readable(resolved ? colors.Ok : colors.TextDim, bg));
        AutomationProperties.SetName(resolveButton, resolved ? Tr("해결됨, 켜짐", "Resolved, on") : Tr("해결됨, 꺼짐", "Resolved, off"));
    }

    private static string Normalize(string? text) => (text ?? "").Replace("\r\n", "\n");

    private static BoardPinComment Copy(BoardPinComment c) => new()
    {
        Id = c.Id,
        TargetItemId = c.TargetItemId,
        X = c.X,
        Y = c.Y,
        Author = c.Author,
        Text = c.Text,
        CreatedAt = c.CreatedAt,
        Resolved = c.Resolved,
    };
}
