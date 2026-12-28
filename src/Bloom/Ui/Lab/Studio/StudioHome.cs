using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.Core;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// 모두 보기: at the left what is listed (StudioHomeSide); at the right the four tools as places to drop (StudioToolCard)
/// and every earlier job as a large picture (StudioHomeCard). It is empty while another page shows, and a job's picture
/// is read when its card comes near the view.
internal sealed class StudioHome : Grid
{
    private const double Gap = 12, Side = 24;

    private readonly IStudioOwner owner;
    private readonly StudioThumbs thumbs;
    private readonly StudioHomeSide side;
    private readonly UniformGrid tools = new() { Rows = 1, Margin = new Thickness(-Gap / 2, 18, -Gap / 2, 0) };
    private readonly StudioJobGrid jobs;
    private readonly ContentControl none = new() { Focusable = false };
    private readonly StudioButton sort = new();
    private readonly TextBlock order = Theme.T(Latest, 13, Theme.P.TextDim, Theme.Regular, false);
    private readonly ScrollViewer scroll;
    private bool byName, entered, wasEmpty;

    public StudioHome(IStudioOwner owner, StudioThumbs thumbs)
    {
        this.owner = owner;
        this.thumbs = thumbs;
        jobs = new StudioJobGrid(owner, thumbs, Gap);
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(StudioLook.Left) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        side = new StudioHomeSide(owner);
        side.Changed += Paint;
        Children.Add(new StudioSide(side));

        foreach (var kind in Enum.GetValues<LabKind>()) tools.Children.Add(new StudioToolCard(kind, owner) { Margin = new Thickness(Gap / 2, 0, Gap / 2, 0) });
        var page = new StackPanel { Margin = new Thickness(Side, 0, Side, Side) };
        page.Children.Add(tools);
        page.Children.Add(Heading());
        none.Margin = new Thickness(0, 36, 0, 0);
        page.Children.Add(none);
        page.Children.Add(jobs);
        scroll = StudioLook.Scroll(page);
        var card = new ContentCard(default) { Child = scroll };
        SetColumn(card, 1);
        Children.Add(card);
        scroll.ScrollChanged += (_, _) => LoadSeen();
    }

    private FrameworkElement Heading()
    {
        var line = new DockPanel { Margin = new Thickness(0, 20, 0, 10), Height = 30 };
        var words = new StackPanel { Orientation = Orientation.Horizontal };
        var mark = Theme.Glyph(StudioLook.SortGlyph, 12, Theme.P.TextDim);
        mark.Margin = new Thickness(0, 0, 8, 0);
        words.Children.Add(mark);
        words.Children.Add(order);
        sort.Height = ActionButton.SmallHeight;
        sort.Role = () => Radii.Control(ActionButton.SmallHeight);
        sort.Padding = new Thickness(11, 0, 11, 0);
        sort.Child = words;
        sort.ToolTip = Tr("정렬", "Order");
        sort.Background = Brushes.Transparent;
        StudioLook.Hovered(sort);
        sort.Bind(() => owner.Picker.Open(
        [
            new PickerItem(Latest, Checked: !byName, Run: () => Order(false)),
            new PickerItem(ByName, Checked: byName, Run: () => Order(true)),
        ], sort, above: false));
        DockPanel.SetDock(sort, Dock.Right);
        line.Children.Add(sort);
        line.Children.Add(StudioLook.Head(Tr("이전 작업", "Earlier jobs")));
        return line;
    }

    private static string Latest => Tr("최신순", "Newest first");

    private static string ByName => Tr("이름순", "By name");

    private void Order(bool name)
    {
        byName = name;
        order.Text = name ? ByName : Latest;
        Paint();
    }

    /// The page comes up; `search`: with the search ready to type in.
    public void Enter(bool search)
    {
        if (!entered)
        {
            side.Reset();
            entered = true;
            scroll.ScrollToTop();
        }
        Paint();
        if (search) side.FocusFind();
    }

    /// Another page shows: the cards and their pictures go.
    public void Leave()
    {
        if (!entered) return;
        entered = false;
        jobs.Show([]);
        thumbs.Drop(StudioJobGrid.PictureWidth);
    }

    /// The account's numbers came anew: the foot of the side says them.
    public void PaintUsage()
    {
        if (entered) side.PaintUsage();
    }

    /// The jobs as they are now, those asked for at the side.
    public void Paint()
    {
        if (!entered) return;
        ColumnDefinitions[0].Width = new GridLength(StudioLook.Left + StudioSide.Room);
        var all = owner.Jobs;
        side.Paint(all);
        var q = new Query(side.Words);
        var next = all;
        if (side.Only is not null || !q.IsEmpty || byName)
        {
            var shown = all.Where(s => (side.Only is null || s.Kind == side.Only) && (q.IsEmpty || Matcher.Score(q, new MatchTarget(LabHomeBlocks.Title(s))) > 0));
            if (byName) shown = shown.OrderBy(LabHomeBlocks.Title, StringComparer.CurrentCultureIgnoreCase);
            next = shown.ToList();
        }
        jobs.Show(next);
        sort.Visibility = next.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        none.Visibility = next.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (next.Count == 0 && (none.Content is null || wasEmpty != (all.Count == 0)))
        {
            wasEmpty = all.Count == 0;
            var words = wasEmpty
                ? new EmptyWords(StudioLook.GridGlyph, Tr("이전 작업이 없습니다.", "No earlier jobs."), Tr("위 도구에 파일을 끌어다 놓아 시작하세요.", "Drop a file on a tool above to start."))
                : new EmptyWords(G.Search, Tr("일치하는 작업이 없습니다.", "No matching jobs."));
            none.Content = new EmptyState(words, _ => { });
        }
        Dispatcher.BeginInvoke(LoadSeen, DispatcherPriority.Loaded);
    }

    /// The strip of jobs in view, after the tools and heading have taken their room.
    private void LoadSeen()
    {
        if (!entered || scroll.ViewportHeight <= 0) return;
        double top = -jobs.TranslatePoint(new Point(), scroll).Y;
        double target = top + ScrollGlide.Shift(scroll);
        jobs.See(Math.Min(top, target), Math.Max(top, target) + scroll.ViewportHeight);
    }

    public void Rename(string id) => jobs.Rename(id);

    /// Ctrl+F types in the search; Esc empties it. True when taken.
    public bool OnKey(Key key, bool ctrl)
    {
        if (key == Key.F && ctrl)
        {
            side.FocusFind();
            return true;
        }
        return key == Key.Escape && side.ClearFind();
    }
}
