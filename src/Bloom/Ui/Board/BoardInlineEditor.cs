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

/// The text box floating over the board: a sticky or Markdown card's text edited in place, a frame's name on one line
/// where it stands, or a pin comment in a small popover. It sits in the same box as the board surface, aligned top-left,
/// and places itself by the viewport. A note is written on its own paper: the box covers it, and the words lie where the
/// painter draws them.
/// Ctrl+Enter (for a name Enter alone) or the focus going elsewhere keeps the text; Esc drops it.
internal sealed class BoardInlineEditor : Border, IStyled
{
    private const double MinEditorWidth = 180;
    private const double MinEditorHeight = 84;

    /// The box of a frame's name: as wide as the frame between the two.
    private const double NameTall = 32, MaxNameWidth = 480;
    private const double CommentWidth = 280;
    private const double Edge = 1.5;

    /// The smallest words that are written on; a note seen smaller than that is written on a larger sheet over it.
    private const double LeastWord = 12;

    /// How far WPF keeps a text box's words from its sides.
    private const double BoxSide = 2;

    /// The hint under the box: its height and how far it stands from it.
    private const double HintTall = 22, HintGap = 6;

    private static readonly Thickness Room = new(10, 8, 10, 8), NameRoom = new(8, 0, 8, 0);

    private readonly BoardUiState state;
    private readonly RotateTransform turn = new();
    private readonly TranslateTransform offset = new();
    private readonly TextBox box;
    private readonly TextBlock author;
    private readonly TextBlock hintWords;
    private readonly SmoothBorder hint;
    private readonly DockPanel commentBar;
    private readonly InvokeBorder resolveButton;
    private readonly TickBox resolveBox = new(false);
    private readonly BoardHostLease hostLease;

    // what is being edited: a card (itemId), a frame's name (frameId) or a comment (a copy of it as it was when opened)
    private string? itemId, frameId;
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
        RenderTransform = new TransformGroup { Children = { turn, offset } };
        BorderThickness = new Thickness(Edge);
        Padding = Room;
        Visibility = Visibility.Collapsed;

        author = Theme.T("", TextSize.Aside, Theme.P.Text, Theme.Semi);
        author.Margin = new Thickness(0, 0, 0, 6);
        box = new TextBox
        {
            FontFamily = Theme.Sans,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            SelectionOpacity = 1,
            Template = Launcher.BareTextBox(),
        };
        box.TextChanged += (_, _) => HoldLease();
        hintWords = Theme.T(Tr("Ctrl+Enter 저장, Esc 취소", "Ctrl+Enter to save, Esc to cancel"), TextSize.Aside, Theme.P.TextDim);
        // under the box, so the words have all of it
        hint = new SmoothBorder
        {
            Child = hintWords,
            Height = HintTall,
            Padding = new Thickness(8, 0, 8, 0),
            Role = () => Radii.Control(HintTall),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Bottom,
            IsHitTestVisible = false,
        };

        var resolveLabel = Theme.Label(Tr("해결됨", "Resolved"), 13, Theme.P.Text, inBorder: true);
        resolveLabel.Margin = new Thickness(8, 0, 0, 0);
        var resolveRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        resolveRow.Children.Add(resolveBox);
        resolveRow.Children.Add(resolveLabel);
        resolveButton = new InvokeBorder(Resolve)
        {
            Height = ActionButton.SmallHeight,
            Padding = new Thickness(8, 0, 10, 0),
            Role = () => Radii.Control(ActionButton.SmallHeight),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = resolveRow,
            IsOn = () => resolved,
        };
        AutomationProperties.SetName(resolveButton, resolveLabel.Text);
        resolveButton.TakePointer(plane: true);
        resolveButton.TakeKeyboard();
        var save = BoardPanelKit.TextButton(Tr("저장", "Save"), CommitAndClose, tone: ButtonTone.Accent);
        var delete = BoardPanelKit.TextButton(Tr("삭제", "Delete"), DeleteComment);
        save.Margin = delete.Margin = new Thickness(ActionButton.Gap, 0, 0, 0);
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

    public bool IsEditing => itemId is not null || frameId is not null || comment is not null;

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

    /// Opens on a frame's name, all of it chosen, so that typing writes a new one.
    public void BeginEditFrame(string id)
    {
        if (frameId != id)
        {
            CommitAndClose();
            if (FindFrame(id) is not { } frame) return;
            frameId = id;
            original = frame.Title;
            Open();
        }
        else FocusText();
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
        resolveBox.On = resolved = copy.Resolved;
        original = Normalize(copy.Text);
        string name = string.IsNullOrWhiteSpace(copy.Author) ? state.LocalNick : copy.Author;
        author.Text = copy.CreatedAt > 0
            ? name + "  " + ToolUi.Ago(DateTimeOffset.FromUnixTimeMilliseconds(copy.CreatedAt).LocalDateTime)
            : name;
        Open();
    }

    /// Puts the editor where its card, frame or pin is now; closes it when that has been deleted meanwhile.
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
            Rect card = BoardCardFace.Card(live), body = BoardCardFace.Body(live, state.Doc);
            var screen = viewport.WorldToScreen(body);
            turn.Angle = live.Rotation;
            (turn.CenterX, turn.CenterY) = (card.Width / 2 * viewport.Zoom, ((card.Height / 2) - (body.Y - card.Y)) * viewport.Zoom);
            if (live.Kind == BoardItemKind.Sticky && LayOnNote(live, screen, viewport.Zoom)) return;
            Width = Math.Max(MinEditorWidth, screen.Width);
            Height = Math.Max(MinEditorHeight, screen.Height);
            if (live.Kind != BoardItemKind.Sticky) box.FontSize = Math.Clamp(12.5 * viewport.Zoom, LeastWord, 32);
            MoveTo(screen.X, screen.Y);
            return;
        }
        turn.Angle = 0;
        if (frameId is not null)
        {
            if (FindFrame(frameId) is not { } frame)
            {
                Close();
                return;
            }
            // over the name, letter on letter
            var name = viewport.WorldToScreen(BoardMarkupPainter.NameAt(frame));
            Width = Math.Clamp(frame.W * viewport.Zoom, MinEditorWidth, MaxNameWidth);
            Height = NameTall;
            box.FontSize = Math.Clamp(BoardMarkupPainter.FrameNameSize * viewport.Zoom, LeastWord, 20);
            MoveInside(name.X - Edge - NameRoom.Left - BoxSide, name.Y - (NameTall / 2), Width, NameTall);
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
        box.FontSize = 14;
        var pin = viewport.WorldToScreen(new Point(comment.X, comment.Y));
        MoveInside(pin.X + (34 * viewport.Zoom), pin.Y - (26 * viewport.Zoom), CommentWidth, ActualHeight > 0 ? ActualHeight : 160);
    }

    /// To (x, y), as far as all of it stays on the board that is in sight.
    private void MoveInside(double x, double y, double wide, double tall)
    {
        if (Parent is FrameworkElement { ActualWidth: > 0, ActualHeight: > 0 } host)
        {
            x = Math.Clamp(x, 8, Math.Max(8, host.ActualWidth - wide - 8));
            y = Math.Clamp(y, 8, Math.Max(8, host.ActualHeight - tall - 8));
        }
        MoveTo(x, y);
    }

    /// The words set as the painter sets them, from where it starts them; under a head, which the box writes like the
    /// rest, the lines after it are the ones that keep their place. True when the words are large enough to be written on
    /// as they lie, and the box is then the note itself; otherwise the caller makes a larger sheet.
    private bool LayOnNote(BoardItem note, Rect screen, double zoom)
    {
        bool exact = BoardPaper.WordSize * zoom >= LeastWord;
        double k = exact ? zoom : LeastWord / BoardPaper.WordSize;
        box.FontSize = BoardPaper.WordSize * k;
        TextBlock.SetLineHeight(box, BoardPaper.LineHeight * k);
        double side = (BoardPaper.PadX * k) - Edge - BoxSide, top = (BoardPaper.PadY * k) - Edge;
        bool headed = BoardPaper.Of(note.Sticky?.ColorSlot).Head(original, BoardPaper.Words(BoardCardFace.Card(note)).Width, out _) is not null;
        Padding = new Thickness(side, top + (headed ? BoardPaper.HeadGap * k : 0), side, top);
        var corners = BoardCardFace.Corners(note, state.Doc);
        CornerRadius = new CornerRadius(corners.TopLeft * k, corners.TopRight * k, corners.BottomRight * k, corners.BottomLeft * k);
        PlaceHint();
        if (!exact) return false;
        (Width, Height) = (screen.Width, screen.Height);
        (offset.X, offset.Y) = (screen.X, screen.Y); // not rounded: the painted words are not either
        return true;
    }

    /// Below the box, in line with its left edge.
    private void PlaceHint() => hint.Margin = new Thickness(-Padding.Left, 0, 0, -(Padding.Bottom + Edge + HintGap + HintTall));

    /// Keeps what was typed and closes. Nothing is written when nothing changed.
    public void CommitAndClose()
    {
        if (!IsEditing) return;
        string text = Normalize(box.Text);
        string before = original;
        string? card = itemId, frame = frameId;
        var kind = itemKind;
        var pin = comment;
        bool stored = commentStored, done = resolved;
        Close();
        if (card is not null) SaveCard(card, kind, before, text);
        else if (frame is not null) SaveFrame(frame, before, text.Trim());
        else if (pin is not null) SaveComment(pin, stored, before, text, done);
    }

    public void Restyle()
    {
        var colors = BoardCanvasColors.FromTheme();
        // the note stays its own colour while it is written on
        var paper = itemId is not null && itemKind == BoardItemKind.Sticky ? BoardPaper.Of(state.FindLiveItem(itemId)?.Sticky?.ColorSlot) : null;
        var ink = paper?.Ink ?? colors.Text;
        Background = paper?.Fill ?? BoardPaintKit.Fill(colors.CardBg);
        BorderBrush = BoardPaintKit.Fill(colors.SelectionStroke);
        box.Foreground = BoardPaintKit.Fill(ink);
        box.CaretBrush = BoardPaintKit.Fill(ink);
        box.SelectionBrush = paper is null ? Theme.P.Selection : BoardPaintKit.Fill(BoardPaintKit.Alpha(ink, 0x30));
        author.Foreground = BoardPaintKit.Fill(ink);
        hint.Background = BoardPaintKit.Fill(colors.CardBg);
        hintWords.Foreground = BoardPaintKit.Fill(colors.TextDim);
        if (paper is not null) return; // its corners, padding and lines follow the zoom (LayOnNote)
        CornerRadius = frameId is null ? Radii.Raised : Radii.Field;
        Padding = frameId is null ? Room : NameRoom;
        PlaceHint();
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
        else if ((key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Control) != 0) || (e.Key == Key.Enter && frameId is not null))
        {
            CommitAndClose();
            e.Handled = true;
        }
        else base.OnPreviewKeyDown(e);
    }

    private void Open()
    {
        bool pinned = comment is not null, named = frameId is not null, note = itemId is not null && itemKind == BoardItemKind.Sticky;
        box.AcceptsReturn = !named;
        box.TextWrapping = named ? TextWrapping.NoWrap : TextWrapping.Wrap;
        box.VerticalAlignment = named ? VerticalAlignment.Center : VerticalAlignment.Stretch;
        box.FontWeight = named ? Theme.Semi : Theme.Regular;
        box.MaxLength = named ? BoardMcpBackend.MaxTitle : BoardMcpBackend.MaxText;
        AutomationProperties.SetName(box, named ? Tr("프레임 이름", "Frame name") : Tr("내용 편집", "Edit text"));
        TextOptions.SetTextFormattingMode(box, note ? TextFormattingMode.Ideal : TextFormattingMode.Display); // as the painter lays a note's words out
        TextBlock.SetLineStackingStrategy(box, note ? LineStackingStrategy.BlockLineHeight : LineStackingStrategy.MaxHeight);
        if (!note) TextBlock.SetLineHeight(box, double.NaN);
        UseLayoutRounding = !note;
        box.Text = original;
        box.MinHeight = pinned ? 64 : 24;
        box.MaxHeight = pinned ? 180 : double.PositiveInfinity;
        author.Visibility = pinned ? Visibility.Visible : Visibility.Collapsed;
        commentBar.Visibility = pinned ? Visibility.Visible : Visibility.Collapsed;
        hint.Visibility = pinned || named ? Visibility.Collapsed : Visibility.Visible;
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
        itemId = frameId = null;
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

    /// An empty name keeps the one before it.
    private void SaveFrame(string id, string before, string text)
    {
        if (text.Length == 0 || text == before || FindFrame(id) is null) return;
        state.ApplyOps([state.Session.Ops.SetField(id, "title", text, BoardOpFactory.NewBatchId())]);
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

    private BoardFrame? FindFrame(string id) => state.Doc.Frames.Find(f => f.Id == id);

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
            if (frameId is not null) box.SelectAll();
            else box.CaretIndex = box.Text.Length;
        },
        DispatcherPriority.Input);

    private void MoveTo(double x, double y)
    {
        offset.X = Math.Round(x);
        offset.Y = Math.Round(y);
    }

    private void Resolve()
    {
        resolveBox.On = resolved = !resolved;
        InvokeBorder.Toggled(resolveButton, resolved);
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
