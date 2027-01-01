using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace Bloom.Ui.Board;

/// What an empty board says and the four ways to begin: 붙여넣기, 파일, 포스트잇, AI에게 맡기기. It is gone with the first
/// thing on the board, and while a drawing tool is in hand so that nothing is in its way. Files dropped on it go to the
/// board under it.
internal sealed class BoardEmptyStart : Grid, IDisposable
{
    private const double CardWidth = 196, CardGap = 12, LabelTall = 56, HeadSize = 21, HeadTall = 30, HeadGap = 32;

    /// The room kept free at the board's sides.
    private const double Side = 24;

    private readonly BoardUiState state;
    private readonly WpfBoardSurface surface;
    private readonly WrapPanel ways = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly StackPanel column = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly ScaleTransform scale = new(1, 1);
    private bool built, disposed;

    public BoardEmptyStart(BoardUiState state, WpfBoardSurface surface)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(surface);
        this.state = state;
        this.surface = surface;
        KeepFoot();
        AllowDrop = true; // only to be told of a drag: see OnDragOver
        column.LayoutTransform = scale;
        Children.Add(column);

        state.SnapshotChanged += Sync;
        state.ToolChanged += Sync;
        SizeChanged += OnSized;
        surface.DragLeave += OnDragGone;
        surface.AddHandler(DragDrop.DropEvent, new DragEventHandler(OnDragGone), handledEventsToo: true); // the board marks it handled
        Sync();
    }

    public void Restyle()
    {
        KeepFoot();
        if (built) Build();
    }

    /// Clear of the row at the board's foot.
    private void KeepFoot() => Margin = new Thickness(0, 0, 0, BoardToolRow.BottomReserve);

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        state.SnapshotChanged -= Sync;
        state.ToolChanged -= Sync;
        SizeChanged -= OnSized;
        surface.DragLeave -= OnDragGone;
        surface.RemoveHandler(DragDrop.DropEvent, new DragEventHandler(OnDragGone));
    }

    /// A drag over the cards belongs to the board under them: they let it through until it is over.
    protected override void OnDragEnter(DragEventArgs e)
    {
        base.OnDragEnter(e);
        IsHitTestVisible = false;
    }

    private void OnDragGone(object sender, DragEventArgs e) => IsHitTestVisible = true;

    private void Sync()
    {
        if (disposed) return;
        bool wanted = state.Tool is BoardTool.Select or BoardTool.Hand && Empty();
        if (wanted && !built) Build();
        Visibility = wanted ? Visibility.Visible : Visibility.Collapsed;
    }

    private bool Empty()
    {
        var doc = state.Doc;
        return doc.Frames.Count + doc.Strokes.Count + doc.Stamps.Count + doc.Comments.Count == 0 && doc.Items.All(i => i.DeletedAt is not null);
    }

    private void OnSized(object sender, SizeChangedEventArgs e) => Fit();

    /// Four in a row, or two over two when that leaves them larger; smaller only when neither fits.
    private void Fit()
    {
        if (!built || ActualWidth < 1 || ActualHeight < 1) return;
        double cardTall = BoardPictograms.WayH + LabelTall + CardInset.Top;
        double Size(int across, int down)
        {
            double w = Wide(across), h = HeadTall + HeadGap + (down * cardTall) + ((down - 1) * CardGap);
            return Math.Min(1, Math.Min((ActualWidth - (Side * 2)) / w, (ActualHeight - (Side * 2)) / h));
        }
        double row = Size(4, 1), square = Size(2, 2);
        bool two = square > row;
        ways.Width = Wide(two ? 2 : 4) + CardGap; // each card carries half the gap at either side
        scale.ScaleX = scale.ScaleY = Math.Max(0.1, two ? square : row);
    }

    private static double Wide(int across) => (across * CardWidth) + ((across - 1) * CardGap);

    private static readonly Thickness CardInset = new(10, 18, 10, 0);

    private void Build()
    {
        built = true;
        column.Children.Clear();
        ways.Children.Clear();
        var head = TutorialParts.Lines(Theme.T(Tr("무엇이든 붙여넣거나 끌어다 놓으면 카드가 됩니다", "Paste or drop anything to make a card"), HeadSize, Theme.P.Text, Theme.Semi), HeadTall);
        head.HorizontalAlignment = HorizontalAlignment.Center;
        head.TextWrapping = TextWrapping.Wrap;
        head.TextAlignment = TextAlignment.Center;
        head.Margin = new Thickness(0, 0, 0, HeadGap - (CardGap / 2));
        head.IsHitTestVisible = false;
        column.Children.Add(head);
        column.Children.Add(ways);
        Add(Tr("붙여넣기", "Paste"), "Ctrl+V", BoardPictograms.Clipboard(), Paste);
        Add(Tr("파일 끌어다 놓기", "Drop files"), "", BoardPictograms.Files(), PickFiles);
        Add(Tr("포스트잇", "Sticky note"), "S", BoardPictograms.Note(), surface.AddNote);
        Add(Tr("AI에게 맡기기", "Ask AI"), "", BoardPictograms.Asked(), () => state.SendToAi([]));
        Fit();
    }

    private void Add(string name, string keys, FrameworkElement picture, Action run)
    {
        const double WordSize = TextSize.Row, KeyGap = 6;
        var label = new StackPanel { Orientation = Orientation.Horizontal, Height = LabelTall, HorizontalAlignment = HorizontalAlignment.Center };
        label.Children.Add(Theme.Label(name, WordSize, Theme.P.Text));
        if (keys.Length > 0)
        {
            var caps = Keys.Caps(keys, KeyTone.OnTile);
            caps.Margin = new Thickness(KeyGap, 0, 0, 0);
            label.Children.Add(caps);
        }
        var content = new StackPanel { Margin = CardInset };
        content.Children.Add(picture);
        content.Children.Add(label);
        var card = ButtonLook.Apply(new InvokeBorder(run)
        {
            Role = () => Radii.Card,
            Width = CardWidth,
            Margin = new Thickness(CardGap / 2),
            Child = content,
        });
        AutomationProperties.SetName(card, name);
        card.TakePointer();
        card.TakeKeyboard();
        ways.Children.Add(card);
    }

    // ── the ways ────────────────────────────────────────────────────────────────────────────────

    private void Paste()
    {
        if (WpfBoardSurface.CanPaste()) surface.Paste(null);
        else state.Tell(Tr("클립보드에 붙여넣을 내용이 없습니다", "Nothing on the clipboard to paste"));
    }

    /// Whoever presses the card instead of dropping on it picks the files here.
    private void PickFiles()
    {
        var dialog = new OpenFileDialog { Title = Tr("파일 추가", "Add files"), Multiselect = true };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true && dialog.FileNames.Length > 0) surface.AddFiles(dialog.FileNames);
    }
}
