using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// The lab's far left, on every page of a job: 새 작업 on top, the earlier jobs as pictures with their names, 모두 보기 at
/// the foot. The items stay as the jobs change, so the list keeps its place and its pictures.
internal sealed class StudioRail : Grid, IStyled
{
    private const double NewHeight = ActionButton.StepHeight, AllHeight = PickerSpace.Row;

    /// The latest jobs listed; the older ones are in 모두 보기.
    private const int Most = 40;

    private readonly IStudioOwner owner;
    private readonly StudioThumbs thumbs;
    private readonly ChoiceList list = new() { Margin = new Thickness(0, 0, 0, 6) };
    private readonly StudioButton fresh, all;
    private readonly SmoothBorder plus;
    private bool making;

    public StudioRail(IStudioOwner owner, StudioThumbs thumbs)
    {
        this.owner = owner;
        this.thumbs = thumbs;
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var col = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        plus = new SmoothBorder
        {
            Width = NewHeight,
            Height = NewHeight,
            Role = () => Radii.Control(NewHeight),
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = Theme.Glyph(G.Add, 15, Theme.P.Text),
        };
        col.Children.Add(plus);
        var word = Theme.T(Tr("새 작업", "New job"), 12, Theme.P.Text, Theme.Regular, false);
        word.HorizontalAlignment = HorizontalAlignment.Center;
        word.Margin = new Thickness(0, 4, 0, 0);
        col.Children.Add(word);
        fresh = new StudioButton { Background = Brushes.Transparent, Margin = new Thickness(10, 10, 10, 8), Role = () => Radii.Row, Child = col, ToolTip = Tr("새 작업 (Ctrl+N)", "New job (Ctrl+N)") };
        ButtonPress.On(fresh, Lay);
        fresh.Bind(() => owner.NewJob());
        Children.Add(fresh);

        var scroll = StudioLook.Scroll(list);
        SetRow(scroll, 1);
        Children.Add(scroll);

        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        var mark = Theme.Glyph(StudioLook.GridGlyph, 13, Theme.P.TextDim);
        mark.Margin = new Thickness(0, 0, 7, 0);
        row.Children.Add(mark);
        row.Children.Add(Theme.Label(Tr("모두 보기", "Show all"), 12, Theme.P.TextDim, inBorder: true));
        all = StudioLook.Hovered(new StudioButton { Height = AllHeight, Margin = new Thickness(6, 4, 6, 8), Role = () => Radii.Row, Background = Brushes.Transparent, Child = row, ToolTip = Tr("모두 보기 (Ctrl+F)", "Show all (Ctrl+F)") });
        StudioLook.Pressed(all, () => owner.ShowJobs());
        SetRow(all, 2);
        Children.Add(all);
        Restyle();
    }

    public void Restyle() => Lay(fresh.IsMouseOver);

    /// 새 작업 lies on the chosen plane while a new job shows, else on a tile.
    private void Lay(bool over) => plus.Background = ButtonLook.Tile(making, over);

    /// The jobs as they are, `shown` the one on screen (null: a new one).
    public void Paint(LabSession? shown)
    {
        making = shown is null;
        Lay(fresh.IsMouseOver);
        var jobs = owner.Jobs.Take(Most).ToList();
        if (shown is not null && jobs.TrueForAll(j => j.Id != shown.Id) && owner.Jobs.FirstOrDefault(j => j.Id == shown.Id) is { } older) jobs.Add(older);
        var had = list.Children.OfType<StudioRailItem>().ToDictionary(i => i.Session.Id);
        var next = new List<StudioRailItem>();
        foreach (var s in jobs)
        {
            var item = had.TryGetValue(s.Id, out var same) ? same : new StudioRailItem(s, owner);
            item.Paint(s, shown?.Id == s.Id, owner.Runs(s), thumbs);
            next.Add(item);
        }
        if (!next.SequenceEqual(list.Children.OfType<StudioRailItem>()))
        {
            list.Children.Clear();
            foreach (var item in next) list.Children.Add(item);
        }
        list.Choose(next.Find(i => i.On), shown?.Id);
    }

    /// Emptied, with the pictures it holds; Paint fills it again.
    public void Clear()
    {
        list.Children.Clear();
        list.Choose(null, null);
    }

    /// The job shown scrolled to, when it is off the list's edge.
    public void Reveal(string id) => list.Children.OfType<StudioRailItem>().FirstOrDefault(i => i.Session.Id == id)?.BringIntoView();

    public void Rename(string id) => list.Children.OfType<StudioRailItem>().FirstOrDefault(i => i.Session.Id == id)?.Rename();
}
