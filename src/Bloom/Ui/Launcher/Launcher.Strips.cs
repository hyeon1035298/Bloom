using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The home's rows of icons (FavStrip) among the keys: the favorites and the most opened apps, as one strip where they
/// are drawn as one, else each a strip and a stop of its own in its block's place. ← → go along a strip, ↑ ↓ from line to
/// line and out of it.
internal sealed partial class Launcher
{
    /// The strips in the keyboard's order, each with the number of rows before it.
    private readonly List<(FavStrip Icons, int At)> strips = [];
    private int stripOn; // the one the selection is or was last in
    private bool inStrip;
    private bool namedStrip;

    private bool StripBelow => inStrip && AtHome && !HomeEditing && strip?.LabelBelow(scroll) == true;

    private void CheckStripLabel()
    {
        if (inStrip && namedStrip != StripBelow) UpdateChrome();
    }

    private FavStrip? strip => stripOn < strips.Count ? strips[stripOn].Icons : null;
    private int stripSel => strip?.Last ?? 0; // its icon

    private void ForgetStrips()
    {
        strips.Clear();
        stripOn = 0;
    }

    /// The icon of item `id`; null: none of them.
    private (FavStrip Icons, int Cell)? FindIcon(string? id)
    {
        if (id is null) return null;
        foreach (var (icons, _) in strips)
            if (icons.Items.FindIndex(x => x.Id == id) is >= 0 and var cell) return (icons, cell);
        return null;
    }

    /// The first keyboard stop on the home: the first favorite, or without any the first icon.
    private (FavStrip Icons, int Cell) FirstIcon() =>
        strips.Find(s => s.Icons.FirstFavorite >= 0).Icons is { } favorites ? (favorites, favorites.FirstFavorite) : (strips[0].Icons, 0);

    /// Icon `i` of the strip the selection is or was last in.
    private void SelectStrip(int i, bool bring = true)
    {
        if (strip is { } icons) SelectIcon(icons, i, bring);
    }

    private void SelectIcon(FavStrip icons, int i, bool bring = true)
    {
        int on = strips.FindIndex(s => s.Icons == icons);
        if (on < 0 || icons.Items.Count == 0) return;
        if (sel >= 0 && sel < rows.Count) rows[sel].Selected = false;
        sel = -1;
        if (on != stripOn) strip?.Select(-1);
        (inStrip, stripOn) = (true, on);
        icons.Select(Math.Clamp(i, 0, icons.Items.Count - 1));
        if (bring) icons.Bring(scroll.ViewportHeight);
        UpdateChrome();
    }

    /// The icons of `s`, wired to choose, run and put in another order. While the home is edited the favorites are only
    /// ordered, and a press on an icon chooses its block.
    internal FavStrip MakeStrip(Section s, HomeSpot? place = null)
    {
        var st = new FavStrip(s.Items, s.HomeParts ?? (s.HomeKey is { } key ? [key] : null), s.StripCut, place)
        {
            LetGo = CatchUp,
            PointToSelect = PicksHome,
        };
        st.Loaded += (_, _) => CheckStripLabel();
        st.Clicked = i =>
        {
            if (EditsHome)
            {
                ChooseIcons(st.KeyOf(i));
                return;
            }
            SelectIcon(st, i);
            RunSelected(null);
        };
        st.RightClicked = i =>
        {
            if (EditsHome) return;
            SelectIcon(st, i);
            OpenActions();
        };
        st.Reordered = (from, to) =>
        {
            var item = st.Items[from];
            string id = item.Id;
            bool had = Favorites.Current.Items.Exists(x => x.Id == id);
            if (!had && item.AsFavorite is null) return;
            string? was = Favorites.Current.Items.SkipWhile(x => x.Id != id).Skip(1).FirstOrDefault()?.Id; // one not shown, too
            if (EditsHome) chosen = (Home.FavoritesKey, KeysOf(Home.FavoritesKey).Count > 1);
            else SelectIcon(st, from); // the moved one stays selected after the refresh
            EditStep(Home.FavoritesKey, () =>
            {
                if (!had) Favorites.Add(item.AsFavorite!);
                Favorites.MoveBefore(id, to);
            }, () =>
            {
                if (had) Favorites.MoveBefore(id, was);
                else Favorites.Remove(id);
            });
            Refresh(true);
        };
        return st;
    }

    /// ↑ ↓ (PageUp/PageDown: more) from row `sel`, or from strip `onStrip` (-1: none), among `rows` rows: the row it lands
    /// on, ~n for strip n, null when there is nowhere to go. A strip is a stop of its own in its block's place, `stripsAt`
    /// rows before it (rising), so the keys go through the blocks in their order (the left column's, then the right one's)
    /// in one column as in two. Single steps wrap around, longer ones stop at the ends.
    internal static int? NextStop(int sel, int onStrip, int delta, int rows, params IReadOnlyList<int> stripsAt)
    {
        int count = rows + stripsAt.Count;
        if (count == 0) return null;
        int at = onStrip >= 0 ? stripsAt[onStrip] + onStrip : sel + stripsAt.Count(before => before <= sel);
        int to = at + delta;
        if (to < 0) to = delta < -1 ? 0 : count - 1;
        else if (to >= count) to = delta > 1 ? count - 1 : 0;
        int passed = 0;
        for (; passed < stripsAt.Count && stripsAt[passed] + passed <= to; passed++)
            if (stripsAt[passed] + passed == to) return ~passed;
        return to - passed;
    }
}
