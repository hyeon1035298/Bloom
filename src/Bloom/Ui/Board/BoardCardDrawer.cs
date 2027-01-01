using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Bloom.Ui.Board;

/// The drawer over the bottom row's 카드 button: every kind of card with a picture of what it makes. One press makes it
/// and closes the drawer. On a narrow board the kinds go on in a second row.
internal sealed class BoardCardDrawer : SmoothBorder
{
    private const double CellWidth = 104, CellGap = 4, WordSize = TextSize.Aside;

    private readonly WrapPanel kinds = new() { Orientation = Orientation.Horizontal };
    private readonly BoardCardMaker maker;
    private readonly Action openLab;
    private readonly Action close;

    /// `openLab` shows the finished experiments to pick from; `close` runs before a card is made.
    public BoardCardDrawer(BoardCardMaker maker, Action openLab, Action close)
    {
        this.maker = maker;
        this.openLab = openLab;
        this.close = close;
        Role = () => Radii.Menu; // round its cells' own corners
        Padding = new Thickness(8 - (CellGap / 2));
        BorderThickness = new Thickness(1);
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Bottom;
        Visibility = Visibility.Collapsed;
        Child = kinds;
        base.Restyle();
    }

    public override void Restyle()
    {
        base.Restyle();
        BoardPanelKit.PaintFloating(this);
        if (kinds.Children.Count > 0) Fill();
    }

    /// Shown in at most `room` across; its pictures are drawn the first time it is.
    public void Open(double room)
    {
        if (kinds.Children.Count == 0)
        {
            BoardPanelKit.PaintFloating(this);
            Fill();
        }
        FitTo(room);
        Visibility = Visibility.Visible;
    }

    public void FitTo(double room) => MaxWidth = Math.Max(CellWidth + 20, room);

    private void Fill()
    {
        kinds.Children.Clear();
        Add(Tr("이미지 파일", "Image file"), BoardPictograms.ImageFile(), maker.PictureFiles);
        Add(Tr("마크다운", "Markdown"), BoardPictograms.Markdown(), maker.Markdown);
        Add(Tr("컬러 토큰", "Color token"), BoardPictograms.ColorToken(), maker.ColorToken);
        Add(Tr("타이포 견본", "Type specimen"), BoardPictograms.Typo(), maker.Typo);
        Add(Tr("비교", "Compare"), BoardPictograms.Compare(), maker.Compare);
        Add(Tr("프레임", "Frame"), BoardPictograms.Frame(), maker.Frame);
        Add(Tr("실험실 결과", "Lab result"), BoardPictograms.LabResult(), openLab);
    }

    private void Add(string name, FrameworkElement picture, Action make)
    {
        void Run()
        {
            close();
            make();
        }
        var words = Theme.T(name, WordSize, Theme.P.TextDim, ellipsis: false);
        words.HorizontalAlignment = HorizontalAlignment.Center;
        words.Margin = new Thickness(0, 11, 0, 0);
        picture.HorizontalAlignment = HorizontalAlignment.Center;
        var column = new StackPanel();
        column.Children.Add(picture);
        column.Children.Add(words);
        var cell = new InvokeBorder(Run)
        {
            Role = () => Radii.Row,
            Width = CellWidth,
            Padding = new Thickness(0, 14, 0, 9),
            Margin = new Thickness(CellGap / 2),
            Child = column,
        };
        AutomationProperties.SetName(cell, name);
        cell.TakePointer(plane: true);
        cell.TakeKeyboard();
        cell.MouseEnter += (_, _) => words.Foreground = Theme.P.Text;
        cell.MouseLeave += (_, _) => words.Foreground = Theme.P.TextDim;
        kinds.Children.Add(cell);
    }
}
