using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Bloom.Lab;

namespace Bloom.Ui;

/// The row on top of the screen: [URL | 이미지 | 영상], the address box (or the name of the picture or video chosen below it),
/// the AI's model chips, 반복 횟수 and 시작. Before the run it is the form; after, it stays as what the run was started with.
internal sealed class TasteStartRow : Grid
{
    private const double Gap = 8;

    private readonly Segmented kinds;
    private readonly TasteAddressBox address = new();
    private readonly SmoothBorder fileField;
    private readonly TextBlock fileName = Theme.T("", 13, Theme.P.TextFaint, Theme.Regular, true);
    private readonly LabAiChips chips;
    private readonly LabRoundsRow rounds;
    private readonly SmoothBorder start;
    private bool canStart;

    public event Action? SourceChanged;
    public event Action? Edited;
    public event Action? Started;

    public TasteStartRow(LabSession session)
    {
        kinds = new Segmented(
            [(TasteSource.Url.Key(), "URL"), (TasteSource.Picture.Key(), Tr("이미지", "Picture")), (TasteSource.Video.Key(), Tr("영상", "Video"))],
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
        chips = new LabAiChips(session) { Margin = new Thickness(Gap * 2, 0, 0, 0) };
        rounds = new LabRoundsRow(LabRoundsRow.Default, Tr("검사에서 나온 문제를 AI가 고치는 최대 횟수", "How many times the AI may fix what the check finds"), note: false)
        {
            Margin = new Thickness(Gap * 2, 0, 0, 0),
        };
        start = ActionButton.Make(Tr("시작", "Start"), true, () =>
        {
            if (canStart) Started?.Invoke();
        });
        start.Margin = new Thickness(Gap * 2, 0, 0, 0);
        start.Padding = new Thickness(22, 0, 22, 0);
        foreach (var width in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto, GridLength.Auto })
            ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        kinds.Margin = new Thickness(0, 0, Gap, 0);
        Place(kinds, 0);
        Place(address, 1);
        Place(fileField, 1);
        Place(chips, 2);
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
        fileName.Text = none ? (Source == TasteSource.Picture ? Tr("아래에 이미지를 끌어다 놓거나 고르세요", "Drop or choose a picture below") : Tr("아래에 영상을 끌어다 놓거나 고르세요", "Drop or choose a video below")) : Path.GetFileName(file!);
        fileName.Foreground = none ? Theme.P.TextFaint : Theme.P.Text;
    }

    /// Whether 시작 can be pressed (the input is there and a browser is).
    public void SetCanStart(bool can)
    {
        canStart = can;
        start.Opacity = can ? 1 : 0.45;
        start.Cursor = can ? System.Windows.Input.Cursors.Hand : System.Windows.Input.Cursors.Arrow;
    }

    /// The run began (or this is a saved one): the row can no longer be changed, and 시작 is gone, the model chips with it
    /// (the composer under the result has the session's model from then on).
    public void Lock(bool locked)
    {
        kinds.IsHitTestVisible = address.IsHitTestVisible = !locked;
        address.Lock(locked);
        rounds.Lock(locked);
        kinds.Opacity = locked ? 0.6 : 1;
        start.Visibility = chips.Visibility = locked ? Visibility.Collapsed : Visibility.Visible;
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
