using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Core;
using Bloom.Search;
using Run = System.Windows.Documents.Run;

namespace Bloom.Ui;

/// The home kept between openings: the blocks the list still holds stay as they are where they would show the same
/// (rows, layout and icons included, the selection starts over), and a block that changed is drawn anew in its place.
/// When a complete page can be shown again, even comparing its blocks can wait until it is on screen (ReopenHome).
/// Blocks taken out and put back were slower than drawn anew (WPF lays a returned block out again, all its rows), so
/// the kept ones never leave the list. A block's key is what it shows: its header, its items' words and icons, a
/// widget's words, colours and sizes, its fold, and the place it is made for; with what every block hangs on
/// (HomeLook). The theme lets them go (ApplyTheme).
/// While the home is edited its blocks come, go and change places, and each that shows the same stays all the same (KeepEdited).
internal sealed partial class Launcher
{
    /// A home block as the list holds it: its key, its box in the list, its rows (in the keyboard's order), its strip.
    private sealed record Block((string Shows, HomeSpot Spot) Key, string? HomeKey, UIElement Holder, List<Row> Rows, FavStrip? Strip);

    private List<Block>? home; // the home as the list holds it whole (null: something else, or still being drawn)
    private (string Look, string Places)? homeLook;

    /// A kept block takes fresh actions in the same order as its visible rows, even when the layout skips items.
    private static (string, HomeSpot) BlockKey(Section s, HomeSheet sheet) => BlockKey(s, sheet.Spot(s));

    private static (string, HomeSpot) BlockKey(Section s, HomeSpot at)
    {
        if (!s.Collapsed) s.PickRows?.Invoke(at);
        return (SectionKey(s, out _), at);
    }

    /// What the list's look hangs on besides its sections: the language, the icon style, the preview split, the screen's scale (text
    /// is laid out for it) and how faint words are on glass; and the blocks' order, columns, widths and heights. The columns
    /// themselves follow the width as it changes (HomeColumns).
    private (string Look, string Places) HomeLook() =>
        ($"{Lang.Code}|{Settings.Current.IconStyle}|{Settings.Current.UsageLogo}|{HomeBook.At}|{Split}|{VisualTreeHelper.GetDpi(this).PixelsPerDip}|{Theme.P.FaintOnGlass}", Home.Arrangement());

    /// A section outside the home can still carry a widget rather than an input key.
    internal static string SectionKey(Section s, out FrameworkElement? widget)
    {
        var b = new StringBuilder().Append('\u001d').Append(s.Title).Append('\u001f').Append(s.Note).Append('\u001f').Append(s.HomeKey)
            .Append(s.LayerKeys is { } stack ? string.Join(",", stack) : null)
            .Append('\u001f').Append(s.Strip).Append(s.StripCut).Append(s.Fallback).Append(s.Reload is null ? "" : "↻").Append(s.Collapsed)
            .Append('\u001f').Append(s.Head).Append(s.Plate).Append('\u001f').Append(s.ChoiceKey);
        widget = s.WidgetKey is null ? s.Widget?.Invoke() : null;
        if (s.WidgetKey is { } key) b.Append(" widget:").Append(key);
        if (widget is not null) Look(b, widget);
        foreach (var i in s.Items)
        {
            b.Append('\u001e').Append(i.Id).Append('\u001f').Append(i.Kind).Append('\u001f').Append(i.Title).Append('\u001f').Append(i.Subtitle)
                .Append('\u001f').Append(i.Accessory).Append(i.AccessoryWarn ? "!" : "").Append(i.AccessoryKeys).Append('\u001f').Append(i.Live is null ? "" : "live").Append('\u001f').Append(i.PrimaryLabel)
                .Append('\u001f').Append(i.StayOpen).Append(i.Pinnable).Append('\u001f').Append(i.Side?.Title).Append(i.Side?.Glyph)
                .Append('\u001f').Append(i.Tip).Append('\u001f').Append(i.Keyword);
            IconKey(b, i.Icon);
            // a favorites folder's tile shows its first items' icons
            if (FavStrip.FolderKids(i) is { } kids)
            {
                b.Append('\u001f').Append(kids.Count);
                foreach (var k in FavStrip.FolderShown(kids)) IconKey(b, k.Icon);
            }
        }
        return b.ToString();
    }

    private static void IconKey(StringBuilder b, IconSpec c) =>
        b.Append('\u001f').Append(c.ShellPath).Append('|').Append(c.CacheKey).Append('|').Append(c.Glyph).Append(c.Accent).Append('|').Append(c.Mono)
            .Append('|').Append(Paint(c.Fill)).Append('|').Append(c.Text).Append(c.Emoji).Append('|').Append(c.Area).Append('|').Append(c.Ai);

    /// What a built element shows, as words: each element's kind, place, size and visibility, its words and colours,
    /// its tooltip, a grid's columns and rows (a usage bar's fill). Two widgets alike here look alike on screen.
    private static void Look(StringBuilder b, object node)
    {
        b.Append('<').Append(node.GetType().Name);
        if (node is FrameworkElement fe)
        {
            b.Append(' ').Append(fe.Visibility).Append(' ').Append(fe.Margin).Append(' ').Append(fe.Width).Append('x').Append(fe.Height)
                .Append(' ').Append(Grid.GetRow(fe)).Append(',').Append(Grid.GetColumn(fe)).Append(',').Append(Grid.GetColumnSpan(fe));
            if (fe.ToolTip is string tip) b.Append(" tip:").Append(tip);
        }
        switch (node)
        {
            case TextBlock t:
                b.Append(Paint(t.Foreground)).Append(' ').Append(t.FontSize).Append(t.FontWeight);
                if (t.Inlines.Count == 0) b.Append(" \"").Append(t.Text).Append('"');
                break;
            case Run r:
                b.Append(" \"").Append(r.Text).Append('"').Append(Paint(r.Foreground)).Append(' ').Append(r.FontSize).Append(r.FontWeight);
                break;
            case Border border:
                b.Append(Paint(border.Background)).Append(Paint(border.BorderBrush));
                break;
            case Panel panel:
                b.Append(Paint(panel.Background));
                break;
            case Gauge bar:
                b.Append(' ').Append(bar.Share).Append(Paint(bar.Fill));
                break;
        }
        if (node is Grid g)
        {
            foreach (var c in g.ColumnDefinitions) b.Append(" c").Append(c.Width);
            foreach (var r in g.RowDefinitions) b.Append(" r").Append(r.Height);
        }
        if (node is DependencyObject d)
            foreach (object child in LogicalTreeHelper.GetChildren(d))
                Look(b, child);
        b.Append('>');
    }

    private static string Paint(Brush? brush) => brush switch
    {
        null => "",
        SolidColorBrush s => " " + s.Color,
        _ => " " + brush.GetType().Name,
    };

    /// The home the list holds, brought up to date in place (Render): false when it can't be (another home, blocks
    /// in another order, more new rows than come at once — in more columns, as many times the rows show), then the home is drawn
    /// anew.
    private bool KeepHome(List<Section> shown, (string, string) look, List<(string, HomeSpot)> keys)
    {
        if (home is null || homeLook != look || !HoldsHome()) return false;
        // The hidden first layout leaves out live blocks. Fill their places only when every prepared block is still
        // there in order; CheckFirstLayout still calls for a fresh frame when the layout changes.
        bool filling = preparedLayout is not null && home.Count < shown.Count;
        if (!filling && home.Count != shown.Count) return false;
        int build = 0, next = 0;
        for (int i = 0; i < shown.Count; i++)
        {
            if (next < home.Count && home[next].HomeKey == shown[i].HomeKey)
            {
                if (homeGrid.Children[next] != home[next].Holder) return false;
                if (home[next++].Key == keys[i]) continue;
            }
            else if (!filling) return false;
            if (shown[i].Widget is null && !shown[i].Strip && !PickedRowsFit(shown[i], homeGrid.Sheet!)) build += shown[i].Items.Count;
        }
        if (next != home.Count || build > (opening ? ScreenRows() : FirstRows) * (homeGrid.Sheet is { } sheet ? Math.Max(1, sheet.Shown.Places.Select(p => p.X).Distinct().Count()) : 1)) return false;
        for (int i = 0; i < shown.Count; i++)
            UpdateBlock(i, shown[i], keys[i]);
        IndexHome();
        return true;
    }

    /// The same while the home is edited, in any order and with any blocks: false only when nothing of it can stay.
    /// One that has just got another size keeps its contents until its turn comes (MakeNext). One from the hand, whose picture showed
    /// all of the former ones, has the new ones before it is seen in its place: cut to that, the former would be one more change.
    private bool KeepEdited(List<Section> shown, (string Look, string Places) look, List<(string, HomeSpot)> keys)
    {
        if (home is null || homeLook?.Look != look.Look || !HoldsHome()) return false;
        var had = home.ToDictionary(b => b.HomeKey!);
        bool comes = shown.Exists(s => !had.ContainsKey(s.HomeKey!)), waits = false; // one that comes can have the place of one that goes
        foreach (var (key, gone) in had)
            if (!shown.Exists(s => s.HomeKey == key)) homeGrid.TakeOff((FrameworkElement)gone.Holder, atOnce: comes);
        home = [];
        for (int i = 0; i < shown.Count; i++)
        {
            var (s, key) = (shown[i], keys[i]);
            if (!had.TryGetValue(s.HomeKey!, out var b)) b = new Block(default, s.HomeKey, PlaceBlock(s), [], null);
            HomeColumns.SetApart(b.Holder, s.HomeApart);
            bool stays = b.Key.Shows == key.Item1 && b.Key.Spot.Like(key.Item2);
            if (stays || MakesInTurn && !homeGrid.Lands(s.HomeKey!) && b.Key.Shows is not null && BlockKey(s, b.Key.Spot) == b.Key)
            {
                Reuse(b, s, live: false);
                waits |= !stays;
            }
            else b = MakeContents(b, s, key);
            home.Add(b);
        }
        homeLook = look;
        IndexHome();
        if (waits) MakeRest();
        return true;
    }

    private bool HoldsHome() => list.Children.Count == 1 && homeGrid.Parent == list && homeGrid.Children.Count - homeGrid.Leaving == home?.Count;

    /// True if the rows or strip have to be indexed again. An unchanged block keeps its controls, not old actions.
    private bool UpdateBlock(int i, Section s, (string, HomeSpot) key, bool live = false)
    {
        var b = i < home!.Count && home[i].HomeKey == s.HomeKey ? home[i] : null;
        if (b is not null && b.Key == key)
        {
            Reuse(b, s, live);
            return false;
        }
        int before = rows.Count;
        var view = MakeBlock(s, key.Item2);
        for (int k = 0; k < view.Rows; k++) view.Add(AddRow(s.Items[k]));
        if (b is not null) homeGrid.Children.RemoveAt(i);
        var holder = PlaceBlock(s, i);
        holder.Children.Add(view);
        var block = new Block(key, s.HomeKey, holder, rows.GetRange(before, rows.Count - before), view.Icons);
        if (b is null) home.Insert(i, block);
        else home[i] = block;
        return true;
    }

    /// Block `b` shows `s` already: it takes the actions of that.
    private void Reuse(Block b, Section s, bool live)
    {
        for (int k = 0; k < b.Rows.Count; k++)
        {
            b.Rows[k].Reuse(s.Items[k], live);
            b.Rows[k].PointToSelect = PicksHome; // it can have been made in the edit, or before it
            (b.Rows[k].Tag as VolumeLevel)?.Restore(); // it moved in place since it was drawn
        }
        if (b.Strip is not { } strip) return;
        strip.Reuse(s.Items, live);
        strip.PointToSelect = PicksHome;
    }

    private void IndexHome()
    {
        rows.Clear();
        ForgetStrips();
        foreach (var b in home!)
        {
            if (b.Strip is not null) strips.Add((b.Strip, rows.Count));
            rows.AddRange(b.Rows);
        }
    }
}
