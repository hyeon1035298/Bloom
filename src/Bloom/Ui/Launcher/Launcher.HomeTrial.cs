using System;
using System.Linq;
using System.Windows.Threading;
using Bloom.Core;

namespace Bloom.Ui;

/// A finished home of 홈 편집's drawer shown in the place of the user's: while its tile is pointed at or has the keyboard,
/// the launcher draws that home, whole and without the tools, and the user's again once it is left. Nothing of it is kept
/// anywhere the settings could be saved from (Home.As). Pressed, it becomes the user's.
internal sealed partial class Launcher
{
    private string? pointedHome; // the tile pointed at now; the home follows when input has had its turn (PointHome)
    private bool pointing;
    private HomeState? tried; // the home shown in the place of the user's
    private double triedFrom; // how far the user's was scrolled before
    private double? scrollBack; // Render's offset as the user's comes back
    private bool glimpse; // what is drawn now is not the user's home (Off): the drawer and the chrome stay as they are

    private HomeState HomeOf(string id) => id switch
    {
        FinishedHome.Now => HomeHistory.Start ?? HomeState.Now(),
        FinishedHome.Previous => HomeHistory.Previous?.State() ?? HomeState.Now(),
        _ => Finished(Array.Find(FinishedHome.All, h => h.Id == id)!),
    };

    /// Lay out the template's blocks for the page, with samples for blocks that can be empty.
    private HomeState Finished(FinishedHome template)
    {
        var state = template.Of(HomeState.Now());
        return Off(state, () =>
        {
            var parts = Engine.Glance(state, out _);
            var sheet = new HomeSheet(parts, BodySize);
            var plan = parts.Select(s => new HomeArrange.Block(s.HomeKey!,
                Top: template.Id == "quiet" && s.HomeKey == "clock",
                Lead: s.HomeKey == (template.Id is "plans" or "office" ? "week" : "aiwork"),
                Foot: s.HomeKey == Home.FavoritesKey)).ToList();
            var fit = template.Id == "quiet" ? sheet.Fit.For(new HomePage([], sheet.Fit.Room, 6)) : sheet.Fit;
            var page = HomeArrange.Of(plan, fit);
            if (template.Id == "quiet") page = page with { Wide = 6 };
            sheet.KeepPage(page);
            return state;
        });
    }

    private T Off<T>(HomeState home, Func<T> make)
    {
        var (editing, before) = (HomeEditing, glimpse);
        (HomeEditing, glimpse) = (false, true);
        try
        {
            return Home.As(home, make);
        }
        finally
        {
            (HomeEditing, glimpse) = (editing, before);
        }
    }

    private void WireTrial(DrawerTile tile)
    {
        tile.MouseEnter += (_, _) => PointHome(tile.Id);
        tile.MouseLeave += (_, _) => LeaveHome(tile.Id);
        tile.GotKeyboardFocus += (_, _) => PointHome(tile.Id);
        tile.LostKeyboardFocus += (_, _) => LeaveHome(tile.Id);
    }

    private void LeaveHome(string id)
    {
        if (pointedHome == id) PointHome(null);
    }

    /// The home to show above (null: the user's). On the way from one tile to the next the user's is not drawn between.
    private void PointHome(string? id)
    {
        pointedHome = id;
        if (pointing) return;
        pointing = true;
        Dispatcher.BeginInvoke(() =>
        {
            pointing = false;
            TryHome();
        }, DispatcherPriority.Input);
    }

    private void TryHome()
    {
        var home = pointedHome is { } id && HomeEditing && drawer is { IsVisible: true } ? HomeOf(id) : null;
        if (home is null && tried is null) return;
        LightHome(home is null ? null : pointedHome);
        if (home is null)
        {
            tried = null;
            scrollBack = triedFrom;
            Refresh(true);
            scrollBack = null;
            return;
        }
        if (tried is null) triedFrom = scroll.VerticalOffset;
        tried = home;
        FollowHome(); // the tools go with the user's
        Refresh(true);
        scroll.ScrollToTop();
    }

    private void LightHome(string? id)
    {
        foreach (var t in drawer!.Row.Tiles) t.Lit = t.Id == id;
    }

    /// Refresh's part for a home shown in the place of the user's: all of it at once, as what comes later would be drawn as
    /// the user's. False: there is none.
    private bool ShowTried()
    {
        if (tried is not { } home || !HomeEditing) return false;
        void Draw()
        {
            sections = Engine.Glance(home);
            Render(sections, null, keepScroll: true);
            drawTo?.Invoke(int.MaxValue);
        }
        return Off(home, () =>
        {
            Draw();
            ChooseNoRow();
            return true;
        });
    }

    /// The drawer is out of sight: the next drawing is of the user's home.
    private void ForgetTrial() => (tried, pointedHome) = (null, null);

    /// A home of the drawer pressed: the user's now, in one step for 되돌리기, the launcher as wide as its columns need.
    /// 지금 홈 and 쓰던 홈 come back with the width they had.
    private void PickHome(string id)
    {
        var (home, left) = (HomeOf(id), HomeState.Now());
        ForgetTrial();
        LightHome(null);
        EditStep(null, () =>
        {
            HomeHistory.Plan = null;
            int was = Settings.Current.Width, found = HomeHistory.StartWidth;
            if (id == FinishedHome.Now) Settings.Current.Width = found;
            else if (id == FinishedHome.Previous && HomeHistory.Previous is { } kept && kept.WidthAfter == found) Settings.Current.Width = Math.Max(kept.Width, LauncherSize.MinWidth);
            if (home.Room == 0)
                Home.As(home, () =>
                {
                    var sheet = new HomeSheet(Engine.Glance(home), BodySize);
                    sheet.KeepPage(sheet.Page, migrating: true);
                    return true;
                });
            home.PutBack(); // saves the settings, the width with them
            if (Settings.Current.Width != was) TakeWidth(was);
            if (!home.Same(left)) KeepLeft(id, left, was);
        });
        Refresh(true);
        scroll.ScrollToTop();
    }

    /// 쓰던 홈 from now on, `id` having taken the place of `left`, with which the launcher was `was` wide. There is one, the
    /// last home of the user's own that was left. Finished homes tried one after another in an editing, changed or not,
    /// leave it there, and so does one brought back in it and left again as it was. A finished home as it was picked is no
    /// home of the user's own: the drawer has it anyway.
    private static void KeepLeft(string id, HomeState left, int was)
    {
        var s = Settings.Current;
        var (found, kept) = (HomeHistory.Previous, HomeBook.Previous);
        bool finished = id is not (FinishedHome.Now or FinishedHome.Previous);
        if (id == FinishedHome.Now) kept = found;
        else
        {
            bool stays = kept is not null && (HomeHistory.Trying || finished && found?.State().Same(left) == true);
            if (!stays && kept?.After != FinishedHome.Arranged(left) && !FinishedHome.Is(left)) kept = PreviousHome.Of(left, was, s.Width);
            else if (!finished && (!stays || kept!.State().Same(found!.State()))) kept = null; // in use again
            if (kept is not null) kept = kept.Widened(was, s.Width) with { After = finished ? FinishedHome.Arranged(HomeState.Now()) : null };
        }
        (HomeBook.Previous, HomeHistory.Trying) = (kept, finished || id == FinishedHome.Now && HomeHistory.StartTrying);
        Settings.Save();
    }

    /// QA: the drawer's home `id` pressed.
    public void PickHomeForQa(string id) => PickHome(id);
}
