using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Bloom.Lab;

namespace Bloom.Ui;

/// The row on top of the screen: [URL | 그림 | 영상], the address box (or the name of the picture or video chosen below it),
/// 반복 횟수 and 시작. Before the run it is the form; after, it stays as what the run was started with.
internal sealed class TasteStartRow : Grid
{
    private const double Gap = 8;

    private readonly Segmented kinds;
    private readonly TasteAddressBox address = new();
    private readonly SmoothBorder fileField;
    private readonly TextBlock fileName = Theme.T("", 13, Theme.P.TextFaint, Theme.Regular, true);
    private readonly TasteRoundsStepper rounds = new();
    private readonly SmoothBorder start;
    private bool canStart;

    public event Action? SourceChanged;
    public event Action? Edited;
    public event Action? Started;

    public TasteStartRow()
    {
        kinds = new Segmented(
            [(TasteSource.Url.Key(), "URL"), (TasteSource.Picture.Key(), Tr("그림", "Picture")), (TasteSource.Video.Key(), Tr("영상", "Video"))],
            TasteSource.Url.Key());
        kinds.Picked += _ =>
        {
            Show();
            SourceChanged?.Invoke();
        };
        fileField = new SmoothBorder { Background = Theme.P.Well, Role = () => Radii.Control(8, 30), Height = 30, Padding = new Thickness(12, 0, 12, 0), Child = fileName };
        fileName.VerticalAlignment = VerticalAlignment.Center;
        address.Edited += () => Edited?.Invoke();
        address.Submitted += () =>
        {
            if (canStart) Started?.Invoke();
        };
        var roundsLabel = Theme.T(Tr("반복 횟수", "Rounds"), 12, Theme.P.TextDim, Theme.Regular, false);
        roundsLabel.Margin = new Thickness(Gap * 2, 0, Gap, 0);
        roundsLabel.ToolTip = Tr("검사에서 나온 문제를 AI가 고치는 최대 횟수", "How many times the AI may fix what the check finds");
        start = ActionButton.Make(Tr("시작", "Start"), true, () =>
        {
            if (canStart) Started?.Invoke();
        });
        start.Margin = new Thickness(Gap * 2, 0, 0, 0);
        start.Padding = new Thickness(22, 0, 22, 0);
        foreach (var width in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto, GridLength.Auto, GridLength.Auto })
            ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        kinds.Margin = new Thickness(0, 0, Gap, 0);
        Place(kinds, 0);
        Place(address, 1);
        Place(fileField, 1);
        Place(roundsLabel, 2);
        Place(rounds, 3);
        Place(start, 4);
        Show();
        SetCanStart(false);
    }

    public TasteSource Source
    {
        get => TasteSources.FromKey(kinds.Value) ?? TasteSource.Url;
        set
        {
            kinds.Set(value.Key());
            Show();
        }
    }

    public TasteAddressBox Address => address;

    /// 시작 can be pressed now.
    public bool CanStart => canStart;

    public int Rounds
    {
        get => rounds.Value;
        set => rounds.Value = value;
    }

    /// The name of the chosen picture or video (the field's text), or null for the hint.
    public void SetFile(string? file)
    {
        bool none = string.IsNullOrEmpty(file);
        fileName.Text = none ? (Source == TasteSource.Picture ? Tr("그림을 아래에 놓거나 고르세요", "Drop or choose a picture below") : Tr("영상을 아래에 놓거나 고르세요", "Drop or choose a video below")) : Path.GetFileName(file!);
        fileName.Foreground = none ? Theme.P.TextFaint : Theme.P.Text;
    }

    /// Whether 시작 can be pressed (the input is there and a browser is).
    public void SetCanStart(bool can)
    {
        canStart = can;
        start.Opacity = can ? 1 : 0.45;
        start.Cursor = can ? System.Windows.Input.Cursors.Hand : System.Windows.Input.Cursors.Arrow;
    }

    /// The run began (or this is a saved one): the row can no longer be changed, and 시작 is gone.
    public void Lock(bool locked)
    {
        kinds.IsHitTestVisible = address.IsHitTestVisible = rounds.IsHitTestVisible = !locked;
        address.Lock(locked);
        rounds.Lock(locked);
        kinds.Opacity = locked ? 0.6 : 1;
        start.Visibility = locked ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Show()
    {
        bool url = Source == TasteSource.Url;
        address.Visibility = url ? Visibility.Visible : Visibility.Collapsed;
        fileField.Visibility = url ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Place(FrameworkElement e, int column)
    {
        e.VerticalAlignment = VerticalAlignment.Center;
        SetColumn(e, column);
        Children.Add(e);
    }
}
