using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// A view with a stage (ViewSpec.Stage, the colour view): over the list, the row selected shown big (ColorStage) and
/// under it the section marked Cells as cards side by side. Both stay put while the list under them scrolls; the cells
/// are rows like the others, in the keyboard's order.
internal sealed partial class Launcher
{
    private readonly Grid listArea = new();
    private readonly StackPanel stageArea = new() { Visibility = Visibility.Collapsed };
    private readonly ColorStage stage = new();
    private readonly UniformGrid cells = new() { Rows = 1 };

    /// Below this height the launcher draws the stage and its cells short (the frames at 760 × 476).
    private const double SmallStageBelow = 600;

    private bool StageOn => View(Mode).Stage;

    /// By the frame's height, which is the one what is in it has: the window's is that times the zoom.
    public bool StageSmall => frame.ActualHeight > 0 && frame.ActualHeight < SmallStageBelow;

    /// The list's place in the body: the stage and the cells over the list, which takes the rest.
    private Grid ListArea()
    {
        listArea.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        listArea.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        stageArea.Children.Add(stage);
        stageArea.Children.Add(cells);
        listArea.Children.Add(stageArea);
        Grid.SetRow(scroll, 1);
        listArea.Children.Add(scroll);
        stage.RecentClicked = c => host.ShowColor(c);
        // a launcher made shorter or taller across the line: the stage and the cells drawn at the other size
        frame.SizeChanged += (_, e) =>
        {
            if ((StageOn || View(Mode).FitsHeight) && IsShowing && e.PreviousSize.Height > 0 && e.PreviousSize.Height < SmallStageBelow != e.NewSize.Height < SmallStageBelow) Refresh(true);
        };
        listArea.SizeChanged += (_, e) =>
        {
            if (e.HeightChanged) rows.ForEach(FitRow);
        };
        return listArea;
    }

    /// The height of a row that is as tall as the view leaves it (Row.HeightIn).
    private void FitRow(Row r)
    {
        if (r.HeightIn is { } high) r.Height = System.Math.Round(high(listArea.ActualHeight > 0 ? listArea.ActualHeight : Height - LauncherSpace.Bands));
    }

    /// The stage shown for the view (or hidden for another), emptied until a row is chosen.
    private void SetStage(bool on)
    {
        stageArea.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (!on)
        {
            stage.Show(null, [], false);
            cells.Children.Clear();
        }
    }

    /// The cells' panel, empty, under the stage, spaced for the launcher's size.
    private Panel StartCells()
    {
        bool small = StageSmall;
        // Row.Cell adds its own half-gap on both sides, even at the two ends.
        double side = LauncherSpace.Side - (small ? 3 : 4);
        cells.Margin = new Thickness(side, small ? 8 : 10, side, small ? 2 : 4);
        return cells;
    }

    /// The stage for `item`: its colour or gradient, or (a row with none, a palette kept) the view's own colour, the
    /// first cell's.
    private void ShowStage(ResultItem? item)
    {
        if (Mode == Mode.Layout) ShowPlace(item); // its picture of the monitors (Launcher.Places.cs)
        if (!StageOn) return;
        var show = Shown(item) ?? Shown(rows.FirstOrDefault()?.Item);
        var recent = ColorBook.Current.Recent.Take(Engine.RecentShown).Select(ColorBook.Parse).OfType<Color>().ToList();
        stage.Show(show, recent, StageSmall);
    }

    private static ColorShow? Shown(ResultItem? item)
    {
        if (item?.Detail is not { } make) return null;
        try
        {
            return make().Show;
        }
        catch (System.Exception e)
        {
            Log.Error("stage " + item.Id, e);
            return null;
        }
    }
}
