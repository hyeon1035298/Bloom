using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Bloom.App;
using Bloom.Board.App;
using Bloom.Board.WebViewer;
using Bloom.Ui.Board;

namespace Bloom.Ui;

/// The board in the launcher (Mode.Board), opened from the rail: LauncherBoard in the place of the search line, the body
/// and the footer.
internal sealed partial class Launcher
{
    /// The board's head stands in the middle of the search line's band, level with the rail's button.
    private const double BoardTop = (LauncherSpace.Bar - BoardHeaderBar.BarHeight) / 2;

    private LauncherBoard? board; // made with the first board shown

    /// The board the launcher was hidden with while its page is kept: the next opening goes on with it.
    private string? boardWaits;

    /// The board the launcher keeps going behind what it shows; null when there is none.
    internal string? KeptBoardId => board?.KeptId;

    /// A board in the launcher's own view; one that a board window has comes forward there. Throws what opening does.
    internal void ShowBoard(BoardManager boards, string id)
    {
        board ??= MakeBoard();
        if (!board.Show(boards, id))
        {
            if (!Pinned) Dismiss();
            return;
        }
        if (Mode == Mode.Board) FocusBox();
        else Go(Mode.Board);
    }

    private LauncherBoard MakeBoard()
    {
        var made = new LauncherBoard(this, BoardWebViewerAssets.GetHtml, new LauncherBoardActions(LeaveBoard, OpenBoardInWindow, () => SetPinned(!Pinned), () => Pinned))
        {
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(0, BoardTop, 0, 0),
        };
        Grid.SetRowSpan(made, layout.RowDefinitions.Count);
        layout.Children.Insert(layout.Children.IndexOf(body), made); // under the launcher's own menus and messages
        made.SizeChanged += (_, _) => ClipBoard();
        PreviewMouseDown += (_, e) => made.OnPress(e);
        KeyDown += BoardKeyLeft;
        return made;
    }

    /// The board ends at the page's round corners.
    private void ClipBoard()
    {
        if (board is not { ActualWidth: > 0, ActualHeight: > 0 } shown) return;
        shown.Clip = SmoothBorder.Shape(new Rect(0, -BoardTop, shown.ActualWidth, shown.ActualHeight + BoardTop), workspacePage.CornerRadius);
    }

    private void LeaveBoard()
    {
        if (Mode == Mode.Board && !host.Quitting) Go(Mode.Root);
    }

    /// 창으로 열기: the same page goes on in a board window, and the launcher goes home (LauncherBoard.GiveUp).
    private void OpenBoardInWindow()
    {
        if (board?.Room is not { } room) return;
        BoardWindow.Open(host.Boards, room.ShownId, BoardWebViewerAssets.GetHtml);
        if (!Pinned) Dismiss();
    }

    /// The launcher hides over the board view. True when its page is kept, and the view waits for the next opening.
    private bool HideBoard()
    {
        string? shown = Mode == Mode.Board ? board?.Room?.ShownId : null;
        boardWaits = shown is not null && board!.Leave() ? shown : null;
        return boardWaits is not null;
    }

    /// The board the launcher was hidden with, while its page is still kept.
    private bool ResumeBoard()
    {
        string? id = boardWaits;
        boardWaits = null;
        return id is not null && board!.Keeps(id) && board.Show(host.Boards, id);
    }

    /// The board view over the whole of the launcher's page, its bar, lines and footer away.
    private void LayBoard()
    {
        var rows = layout.RowDefinitions;
        rows[0].Height = new GridLength(BoardTop + BoardHeaderBar.BarHeight);
        rows[1].Height = rows[3].Height = rows[4].Height = new GridLength(0);
        footLine.Visibility = foot.Visibility = Visibility.Collapsed;
        body.Margin = default;
        board?.SetLeadStart(BackCenter - (BarButtonSize - 4) / 2);
        ClipBoard();
    }

    /// The parts that stand aside for the board view, and the view itself.
    private void ShowBoardView(bool on)
    {
        bar.Visibility = searchLine.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        if (on) contentCard.Visibility = Visibility.Collapsed;
        else if (contentCard.Visibility == Visibility.Collapsed) contentCard.Visibility = Visibility.Visible; // hidden behind the usage page it stays so
        if (board is not null) board.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
    }

    /// Before whatever has the keyboard: the launcher's own two keys, then the board's.
    private void BoardKey(KeyEventArgs e, Key key, ModifierKeys mods)
    {
        if (mods == ModifierKeys.Control && key == Key.P) SetPinned(!Pinned);
        else if (mods == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.O) OpenBoardInWindow();
        else
        {
            if (!railHost.IsKeyboardFocusWithin) board?.OnKey(e);
            return;
        }
        e.Handled = true;
    }

    /// What neither the board nor the control with the keyboard had a use for: Esc leaves a field first, then the view.
    private void BoardKeyLeft(object sender, KeyEventArgs e)
    {
        if (Mode != Mode.Board || e.Handled) return;
        if (e.Key == Key.Escape && e.OriginalSource is TextBoxBase) FocusBox();
        else if (e.Key == Key.Escape) Go(Mode.Root);
        else if (e.Key == Key.F6 && Keyboard.Modifiers is ModifierKeys.None or ModifierKeys.Shift) StepFocus((Keyboard.Modifiers & ModifierKeys.Shift) != 0);
        else if (!GlobalKey(e.Key, Keyboard.Modifiers)) return;
        e.Handled = true;
    }
}
