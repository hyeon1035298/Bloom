using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// 홈 편집's drawer (Ui\HomeDrawer) under the home: every block that is not on it as a tile with its picture, by tabs, and
/// the finished homes. A block's tile pressed puts it in where the columns end first; dragged, where it is let go
/// (Launcher.HomeDrag.cs). It is made as the home is first drawn for editing and goes with all it holds when that ends.
/// The homes pointed at in it: Launcher.HomeTrial.cs. Its pictures: Launcher.HomePictures.cs. With 홈 편집's panel out it is
/// the last of its pages (Launcher.HomePanel.cs), made when that is first turned to, and neither folds nor lies on the home.
internal sealed partial class Launcher
{
    /// The tabs that are no HomeTab.
    private const string AllTab = "all", HomesTab = "homes";

    /// Prefix for tiles that are already on the home.
    private const string AwayId = "on:";

    private HomeDrawer? drawer;
    private readonly Dictionary<string, DrawerTile> drawerTiles = [];
    private HomePictures? pictures;
    private HomeState? homeFound; // the one 지금 홈 stands for (HomeHistory.Start) in the pictures
    private string drawerTab = AllTab;
    private bool drawerFolded = true, drawerAside; // by the user; while a block is resized or moved (FoldDrawer)

    private static (string, string)[] DrawerTabs =>
    [
        (AllTab, Tr("전체", "All")), (HomesTab, Tr("완성된 홈", "Ready-made homes")),
        (nameof(HomeTab.Ai), "AI"), (nameof(HomeTab.Plans), Tr("일정과 메모", "Schedule and notes")), (nameof(HomeTab.Files), Tr("파일", "Files")),
        (nameof(HomeTab.System), Tr("시스템", "System")), (nameof(HomeTab.Tools), Tr("도구", "Tools")), (nameof(HomeTab.Lab), Tr("실험실", "Lab")),
    ];

    // ── there or not ────────────────────────────────────────────────────────────────────────────

    /// The drawer as the edited home is drawn: made the first time, its tiles those of now.
    private void FillDrawer()
    {
        if (!HomeEditing || glimpse || panel is { Tab: not PanelTab.Add }) return;
        bool made = drawer is null;
        var d = drawer ??= MakeDrawer();
        if (homeFound != HomeHistory.Start) // changed elsewhere meanwhile: the user's homes in the drawer are others now
        {
            homeFound = HomeHistory.Start;
            pictures!.Forget(FinishedHome.Now);
            pictures!.Forget(FinishedHome.Previous);
        }
        var now = TilesNow(out string? words);
        int first = panel is null ? (int)(body.ActualWidth / DrawerTile.Least) + 1 : 10;
        if (made && now.Count > first) // those past its end come once the home is drawn
        {
            now = now[..first];
            Dispatcher.BeginInvoke(() =>
            {
                if (drawer == d) FillDrawer();
            }, DispatcherPriority.ContextIdle);
        }
        if (!d.Row.Set(now)) box.Focus(); // the last tile, which had the keyboard, is gone
        d.Words = words;
        d.Help = (panel is null, drawerTab == HomesTab) switch
        {
            (true, true) => Tr("가리키면 위에 미리 보이고, 누르면 바뀝니다", "Point to preview above, click to apply"),
            (true, false) => Tr("누르면 들어가고, 끌면 원하는 자리에 놓입니다", "Click to add, or drag it where you want"),
            (_, true) => Tr("가리키면 홈에 미리 보이고, 누르면 바뀝니다", "Point to preview on Home, click to apply"),
            _ => Tr("누르면 들어가고, 홈으로 끌면 원하는 자리에 놓입니다", "Click to add, or drag it onto Home where you want"),
        };
        WantPictures();
    }

    private HomeDrawer MakeDrawer()
    {
        pictures = new HomePictures(Dispatcher, DrawPicture);
        pictures.Made += id =>
        {
            foreach (var t in drawerTiles.Values)
                if (t.Shows == id) ShowPicture(t);
        };
        var d = new HomeDrawer(DrawerTabs, drawerTab, PickDrawerTab, PressFold, upright: panel is not null) { Folded = DrawerShut };
        d.Row.Turned += WantPictures;
        d.IsVisibleChanged += (_, _) =>
        {
            if (d.IsVisible) WantPictures();
            else
            {
                pictures?.Rest();
                ForgetTrial();
            }
        };
        // a press of the pointer takes the keyboard off a tile and leaves it with the window: the search line has it then
        d.IsKeyboardFocusWithinChanged += (_, _) => Dispatcher.BeginInvoke(() =>
        {
            if (ReferenceEquals(Keyboard.FocusedElement, this)) box.Focus();
        }, DispatcherPriority.Input);
        if (panel is not null)
        {
            panel.Pages.Children.Add(d);
            return d;
        }
        d.VerticalAlignment = VerticalAlignment.Bottom;
        d.Row.FitHeight(body.ActualHeight);
        Panel.SetZIndex(d, 10);
        body.Children.Add(d);
        return d;
    }

    /// Folded by the user, or out of the way of what is dragged; on the panel it is neither.
    private bool DrawerShut => panel is null && (drawerFolded || drawerAside);

    /// With every change of the view: the drawer shows while the edited home does, and goes once the editing has ended.
    private void ShowDrawer()
    {
        if (drawer is not { } d) return;
        if (HomeEditing)
        {
            d.Visibility = Mode == Mode.Root && box.Text.Length == 0 && panel is null or { Tab: PanelTab.Add } ? Visibility.Visible : Visibility.Collapsed;
            return;
        }
        DropDrawer();
        (drawerTab, drawerFolded, drawerAside) = (AllTab, true, false);
    }

    /// The drawer gone with its tiles and pictures; another look or the end of the editing (ShowDrawer) wants it so.
    private void DropDrawer()
    {
        if (drawer is not { } d) return;
        if (d.IsKeyboardFocusWithin) box.Focus();
        if (tried is not null) sections = Engine.Root("");
        ((Panel)d.Parent).Children.Remove(d);
        pictures?.Rest();
        ForgetTrial();
        drawerTiles.Clear();
        (drawer, pictures, homeFound) = (null, null, null);
    }

    /// The drawer folded or opened by its own button; it stays so.
    private void PressFold(bool folded)
    {
        drawerFolded = folded;
        if (panel is not null)
        {
            if (!folded) TurnPanel(PanelTab.Add);
            return;
        }
        if (drawer is not { } d) return;
        if (folded && d.IsKeyboardFocusWithin) box.Focus();
        d.Folded = folded || drawerAside;
        if (!folded) WantPictures();
    }

    /// The drawer out of the way while a block is resized or moved (`folded`), and back. What is in sight stays where it is:
    /// the home has room under it meanwhile for what the view gains, and `room` for what the blocks may get lower.
    private void FoldDrawer(bool folded, double room = 0)
    {
        drawerAside = folded;
        // Pin the actual offset, not a request past the end that the new room would let through.
        if (folded && room > 0) scroll.ScrollToVerticalOffset(scroll.VerticalOffset);
        ((FrameworkElement)scroll.Content).Margin = new Thickness(0, 0, 0, folded ? room : 0);
        if (drawer is { } d) d.Folded = DrawerShut;
    }

    private void PickDrawerTab(string tab)
    {
        drawerTab = tab;
        PointHome(null);
        FillDrawer();
        drawer?.Row.Rewind();
    }

    // ── what is in it ───────────────────────────────────────────────────────────────────────────

    /// The chosen tab's tiles; `words`: said in their place where there is nothing to put in. The blocks are in the order of
    /// their kinds, so that the others stay where they are as one is put in, and among all of them the parts come after;
    /// those that are on without a place on the home, having nothing to show, are the last.
    private List<DrawerTile> TilesNow(out string? words)
    {
        words = null;
        if (drawerTab == HomesTab)
        {
            List<DrawerTile> homes = [HomeTile(FinishedHome.Now, Tr("지금 홈", "Current home"))];
            if (HomeHistory.Previous is not null) homes.Add(HomeTile(FinishedHome.Previous, Tr("쓰던 홈", "Previous home")));
            return [.. homes, .. FinishedHome.All.Select(h => HomeTile(h.Id, h.Name))];
        }
        var keys = drawerTab == AllTab ? Home.Kinds.Select(k => k.key) : Home.Tabs.First(t => t.tab.ToString() == drawerTab).keys;
        var offered = Home.Offered().ToHashSet();
        // The tab lists kinds, but each checked tile takes off just the instance it stands for.
        var away = Home.Order().Where(w => w.On && Features.Shows(w.Key) && HomeSamples.CanBeAway(w.Key) && !homeShown.Contains(w.Identity))
            .ToLookup(w => w.Key, w => w.Identity);
        List<DrawerTile> made = [.. keys.Where(offered.Contains).Select(BlockTile)];
        if (drawerTab == AllTab) made.AddRange(PcPart.All.Select(p => p.HomeKey).Where(offered.Contains).Select(BlockTile));
        made.AddRange(keys.SelectMany(key => away[key]).Select(AwayTile));
        if (made.Count == 0) words = Tr("더 넣을 블록이 없습니다", "No more blocks to add");
        return made;
    }

    /// The tile `id`, the same one as long as the drawer is there.
    private DrawerTile TileOf(string id, Func<DrawerTile> make)
    {
        if (drawerTiles.TryGetValue(id, out var tile)) return tile;
        drawerTiles[id] = tile = make();
        ShowPicture(tile);
        return tile;
    }

    /// A block that can be put in.
    private DrawerTile BlockTile(string key) => TileOf(key, () =>
    {
        void Press() => AddShortest(key);
        var tile = new DrawerTile(key, Home.Name(key), Press, shows: key, mark: G.Add);
        WireCard(tile, key, Press);
        return tile;
    });

    /// A block that is on and has nothing to show: pressed, it goes off, but for the commands, which are picked then.
    private DrawerTile AwayTile(string key) => TileOf(AwayId + key, () => new DrawerTile(AwayId + key, Home.Name(key), () =>
    {
        if (key == CommandsKey)
        {
            PickCommands();
            return;
        }
        PutAway(key);
    }, shows: key, mark: G.Check));

    private void PutAway(string key)
    {
        EditStep(key, () =>
        {
            Home.Set(key, false);
            if (homeGrid.Sheet is { } sheet) sheet.Keep(sheet.Plan); // the page kept a place for it
        });
        Refresh(true);
    }

    private DrawerTile HomeTile(string id, string name) => TileOf(id, () =>
    {
        var tile = new DrawerTile(id, name, () => PickHome(id), shows: id, home: true);
        WireTrial(tile);
        return tile;
    });

    // ── its pictures ────────────────────────────────────────────────────────────────────────────

    /// The pictures of the tiles in sight that have none yet are drawn next.
    private void WantPictures()
    {
        if (drawer is { IsVisible: true, Folded: false } d) pictures!.Want([.. d.Row.InSight.Select(t => t.Shows).OfType<string>()]);
    }

    /// The picture a tile stands with, once it is there, and what the tile says when pointed at: that it is no picture of
    /// what the user has where it is not.
    private void ShowPicture(DrawerTile tile)
    {
        var picture = tile.Shows is { } id ? pictures!.Of(id) : null;
        if (picture is not null) tile.Show(picture);
        string? what = tile.IsHome ? null : tile.Id == AwayId + CommandsKey ? Tr("명령 고르기", "Choose Commands")
            : tile.Id.StartsWith(AwayId, StringComparison.Ordinal) ? Tr("보여 줄 내용이 생기면 나타납니다", "Appears once there is something to show")
            : tile.Shows is { } key && Home.About(key) is { Length: > 0 } about ? about : null;
        if (picture is { Sample: true }) what = (what is null ? "" : what + "\n") + Tr("예시 그림", "Sample picture");
        if (what is not null) tile.ToolTip = what;
    }

    // ── a block put in ──────────────────────────────────────────────────────────────────────────

    private Section? TileSection(string key)
    {
        var home = Alone(key);
        return Off(home, () => Engine.Glance(home, out _)).FirstOrDefault();
    }

    private HomeFit FitForNew(HomeSheet sheet, string key) =>
        TileSection(key) is { } section ? sheet.With(key, section) : sheet.Plan.Fit;

    private void AddShortest(string key)
    {
        if (homeGrid.Sheet is not { } sheet || Home.IsOn(key)) return; // a second press before its tile has gone
        if (sheet.Add(key, sheet.Plan, FitForNew(sheet, key)) is { } home) AddBlock(sheet, key, home);
    }

    /// The same change for a tile pressed as for one dragged to a place.
    private void AddBlock(HomeSheet sheet, string key, HomePlan home)
    {
        EditStep(key, () =>
        {
            Home.Set(key, true);
            sheet.Keep(home);
        });
        chosen = (key, false);
        Refresh(true);
        if (chosen is null && key == CommandsKey) PickCommands();
        else if (chosen is null) ShowToast(Tr($"‘{Home.Name(key)}’ 블록을 넣었습니다. 보여 줄 내용이 생기면 나타납니다", $"Added ‘{Home.Name(key)}’ block. It appears once there is something to show"));
        else
        {
            if (BlockOf(key) is { Keys.Count: > 1 }) ChooseBlock(key, part: true, turn: false);
            BringChosen();
        }
    }

    /// From the top of the drawer to where a tile opens a place on the home.
    private const double OutOfDrawer = 28;

    private Canvas? aloft; // over the whole launcher: the picture the pointer takes along
    private readonly TranslateTransform aloftBeside = new(); // the same picture on the panel, from which it comes

    /// A tile is dragged: its picture comes off it and its place in the row stays, empty.
    private void LiftTile(Hold h)
    {
        var tile = (DrawerTile)h.By;
        var picture = tile.Copy();
        picture.Opacity = 0.96;
        picture.Lift(22, 5, 0.35);
        aloft = new Canvas { IsHitTestVisible = false, Children = { picture } };
        Grid.SetRowSpan(aloft, layout.RowDefinitions.Count);
        layout.Children.Add(aloft);
        picture.RenderTransform = h.Move;
        tile.Held = true;
        if (panel is null) return;
        var beside = tile.Copy();
        beside.Opacity = picture.Opacity;
        beside.Lift(22, 5, 0.35);
        beside.RenderTransform = aloftBeside;
        panel.Aloft.Children.Add(beside);
    }

    private void DropTile(Hold h)
    {
        layout.Children.Remove(aloft);
        aloft = null;
        panel?.Aloft.Children.Clear();
        ((DrawerTile)h.By).Held = false;
        if (drawer is not null) drawer.Opacity = 1;
    }


    /// The picture under the pointer at `p` (homeGrid's coordinates); whether it is over the home, where a block lands. On
    /// its way out of the drawer it is not until it has passed the home's lower end, which would scroll under it.
    private bool TileOverHome(Hold h, Point p)
    {
        var at = homeGrid.TranslatePoint(p, layout);
        (h.Move.X, h.Move.Y) = (at.X - h.Grab.X + DrawerTile.Gap / 2, at.Y - h.Grab.Y);
        if (drawer is not { } d) return false;
        var here = homeGrid.TranslatePoint(p, scroll);
        bool over = here.Y >= 0 && here.Y < scroll.ActualHeight && here.X >= 0 && here.X < scroll.ActualWidth;
        if (panel is not null)
        {
            var beside = homeGrid.TranslatePoint(p, panel.Aloft);
            (aloftBeside.X, aloftBeside.Y) = (beside.X - h.Grab.X + DrawerTile.Gap / 2, beside.Y - h.Grab.Y);
            over &= !new Rect(panel.Aloft.RenderSize).Contains(beside); // it may stand over the launcher's end
        }
        else
        {
            over &= d.Opacity == 0 || homeGrid.TranslatePoint(p, d).Y < -OutOfDrawer;
            if (over) d.Opacity = 0; // hiding the source itself would lose its capture
        }
        return over;
    }

    // ── keys ────────────────────────────────────────────────────────────────────────────────────

    /// Tab goes from the search line to the drawer and back. In the drawer the arrows go along it, Enter and Space are its
    /// tile's or button's own (left to come to it), Ctrl's keys and Esc the launcher's, and anything typed goes to the
    /// search line. True: the key is dealt with. With the panel out Tab goes to that, whose keys are its own (PanelKey).
    private bool DrawerKey(KeyEventArgs e, Key key, bool ctrl)
    {
        if (!EditsHome || panel is null && drawer is not { IsVisible: true }) return false;
        var d = panel is null ? drawer : null;
        bool inside = d?.IsKeyboardFocusWithin == true;
        if (key == Key.Tab && !ctrl)
        {
            e.Handled = true;
            bool back = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            if (inside) box.Focus();
            int current = inside || ChosenBlock is not { } chosenBlock ? back ? editedBlocks.Count : -1 : editedBlocks.IndexOf(chosenBlock);
            int next = current + (back ? -1 : 1);
            if (next >= 0 && next < editedBlocks.Count)
            {
                ChooseBlock(editedBlocks[next].Key);
                BringChosen();
            }
            else if (d is null) panel!.TakeKeys();
            else if (!inside)
            {
                PressFold(false);
                d.TakeFocus();
            }
            return true;
        }
        if (d is null) return false;
        if (key == Key.Escape && !drawerFolded)
        {
            PressFold(true);
            return e.Handled = true;
        }
        if (!inside || ctrl || key is Key.Escape or Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl) return false;
        if (Hotkeys.Pressed(e) is Key.Enter or Key.Space) return true;
        if (d.Walk(key)) return e.Handled = true;
        box.Focus();
        return false;
    }

    // ── QA ──────────────────────────────────────────────────────────────────────────────────────

    public HomeDrawer? DrawerForQa => drawer;

    /// QA: the tab `tab` (HomeTab's name, "all" or "homes") picked.
    public void DrawerTabForQa(string tab)
    {
        if (drawer is null) return;
        (drawerTab, drawerFolded) = (tab, false);
        DropDrawer();
        Refresh(true);
    }

    public void FoldDrawerForQa(bool folded) => PressFold(folded);

    /// QA: the finished home `id` pointed at (null: left).
    public void PointHomeForQa(string? id) => PointHome(id);

    /// QA: no picture of a tile in sight is still to come.
    public bool PicturesDoneForQa => drawer is { } d && d.Row.InSight.All(t => t.Shows is null || pictures!.Of(t.Shows) is not null);
}
