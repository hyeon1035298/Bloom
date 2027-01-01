using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shell;

namespace Bloom.Ui;

internal sealed partial class ChatWindow
{
    private ChatDetailPanel detail = null!;
    private SmoothBorder detailKey = null!;
    private ChatDetail currentDetail;
    private int detailCount = -1;
    // Follow a deliberate choice across threads in this window. Until the first
    // choice, a new tool event must not reflow an answer while it is being read.
    private bool? detailChoice;

    private Grid WithDetail()
    {
        detail = new ChatDetailPanel(BarHeight, BarEnd, ToggleDetail, chat.ScrollTo, () => host.OpenSettings("accounts"));
        detailKey = DetailKey();
        WindowChrome.SetIsHitTestVisibleInChrome(detailKey, true);

        var sheet = new Grid();
        sheet.ColumnDefinitions.Add(new ColumnDefinition());
        sheet.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        sheet.Children.Add(main);
        Grid.SetColumn(detail, 1);
        sheet.Children.Add(detail);
        return sheet;
    }

    private InvokeBorder DetailKey()
    {
        bool Opened() => detail.Visibility == Visibility.Visible;
        var glyph = new Border
        {
            Width = 12,
            Height = 12,
            CornerRadius = new CornerRadius(2),
            BorderThickness = new Thickness(1),
            Child = new Border { Width = 1, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 3, 0) },
        };
        var key = new InvokeBorder(ToggleDetail)
        {
            Width = HeadKey.Height,
            Height = HeadKey.Height,
            Margin = new Thickness(ButtonsGap, 0, ButtonsGap, 0),
            Role = () => Radii.Control(HeadKey.Height),
            ToolTip = Tr("자세히", "Details"),
            Visibility = Visibility.Collapsed,
            Child = glyph,
            IsOn = Opened,
            Look = b =>
            {
                b.Background = Opened() ? Theme.P.SegOn : Brushes.Transparent;
                glyph.BorderBrush = ((Border)glyph.Child).Background = Opened() ? Theme.P.Text : Theme.P.TextDim;
            },
        };
        key.MouseEnter += (_, _) => key.Background = Theme.P.Hover;
        key.MouseLeave += (_, _) => key.Restyle();
        key.TakePointer();
        key.TakeKeyboard();
        return key;
    }

    private void ToggleDetail()
    {
        detailChoice = detail.Visibility != Visibility.Visible;
        FitDetail(root.ActualWidth);
    }

    /// Only the open thread is loaded. During a stream, look at its tail, not the text or the whole transcript.
    private void FollowDetail(bool update = false)
    {
        int? previous = update && detailCount == thread.MessageCount ? (currentDetail.Useful ? currentDetail.Index : -1) : null;
        var next = labSide || thread.Archive is not null ? default : ChatDetail.Latest(thread.Messages, previous);
        detailCount = thread.MessageCount;
        if (update && next == currentDetail) return;
        currentDetail = next;
        FitDetail(root.ActualWidth);
        if (detail.Visibility == Visibility.Visible) detail.Show(currentDetail);
    }

    /// Decide before measuring the conversation. Never let the panel's own width decide whether it fits.
    private void FitDetail(double width)
    {
        bool available = !labSide && currentDetail.Useful && ChatLayout.DetailFits(width);
        bool show = available && (detailChoice ?? (!currentDetail.Streaming || detail.Visibility == Visibility.Visible));
        if (!available && detailKey.IsKeyboardFocused && !labSide) input.Focus();
        detailKey.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
        if (show == (detail.Visibility == Visibility.Visible)) return;
        if (!show && detail.IsKeyboardFocusWithin && !labSide)
        {
            if (available) detailKey.Focus();
            else input.Focus();
        }
        detail.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        detail.Show(show ? currentDetail : default);
        detailKey.Restyle();
        InvokeBorder.Toggled(detailKey, show);
        PlaceCaption();
    }
}
