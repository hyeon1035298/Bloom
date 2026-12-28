using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.Core;

namespace Bloom.Ui;

/// What `Head` (PageHead) shows of the open page: its name, what it is about and its groups as parts to go to, the one
/// being read marked. What a page is about stands beside its name while that has room, else as the page's first line.
internal sealed partial class SettingsView
{
    /// Where a part's title lands when it is gone to, from the page's top: the end of the part before it stays in sight.
    private const double PartTop = 84;

    /// A part counts as the one being read once its title is this much past where it lands.
    private const double ReadPast = 24;

    private string pageAbout = ""; // what the open page is about
    private TextBlock? aboutLine; // the same, as the page's first line (hidden while the head has it)
    private string? headOf; // the page `Head` shows, or null while filtering
    private bool wheeled; // the wheel moved the page: the part being read follows

    /// The head's clicks, and the part being read as the page is scrolled by hand (the wheel, the scroll bar). A scroll
    /// that follows the chosen line marks that line's part instead (Select).
    private void FollowHead()
    {
        Head.Picked += title => ScrollGroup(title);
        Head.AboutMoved += PlaceAbout;
        PreviewMouseWheel += (_, _) => wheeled = true;
        ScrollChanged += (_, e) =>
        {
            if (e.OriginalSource != this || e.VerticalChange == 0) return;
            if (wheeled || Mouse.Captured is not null) MarkRead();
            wheeled = false;
        };
    }

    /// The head of what was just built: the open page's, or while filtering how many lines matched.
    private void ShowHead(string filter)
    {
        if (filter.Length > 0)
        {
            headOf = null;
            if (rows.Count > 0) Head.Show(Tr("일치하는 설정", "Matching settings"), hits.Values.Sum().ToString(System.Globalization.CultureInfo.CurrentCulture), null, [], null);
            else Head.Show(Tr("설정 찾기", "Search settings"), "", null, [], null);
            return;
        }
        var page = pages.Find(p => p.key == current);
        string name = page.title ?? "";
        var parts = heads.Select(h => h.title).Distinct().Select(t => (t, PartName(t, name))).ToList();
        // the same page built again keeps the part being read
        string? mark = headOf == current && Head.Marked is { } was && parts.Exists(p => p.t == was) ? was : null;
        headOf = current;
        (string, Action)? up = page.parent is { } parent ? (pages.Find(p => p.key == parent).title, () => Go(parent)) : null;
        if (!Head.Show(name, pageAbout, up, parts, mark)) FocusFilter?.Invoke();
        if (Head.List is { } list) dropdowns.Add(list);
        PlaceAbout();
    }

    /// A part's name without its page's ("작업표시줄 폴더" on 작업표시줄 → 폴더).
    internal static string PartName(string title, string page)
    {
        string name = title.StartsWith(page + " ", StringComparison.Ordinal) && title.Length > page.Length + 1 ? title[(page.Length + 1)..] : title;
        return char.ToUpper(name[0], System.Globalization.CultureInfo.CurrentCulture) + name[1..];
    }

    private static TextBlock AboutLine(string about)
    {
        var line = Theme.T(Hangul.KeepAll(about), AboutSize, Theme.P.TextOnFrame, ellipsis: false);
        line.LineHeight = AboutTall;
        line.TextWrapping = TextWrapping.Wrap;
        line.MaxWidth = 720; // a readable measure on a wide window
        line.HorizontalAlignment = HorizontalAlignment.Left;
        line.Margin = new Thickness(Side + TitleInset, FirstGap - 2, Side, 0);
        return line;
    }

    private void PlaceAbout()
    {
        if (aboutLine is not null) aboutLine.Visibility = Head.AboutShown ? Visibility.Collapsed : Visibility.Visible;
    }

    private void MarkPart(string title)
    {
        if (heads.Exists(h => h.title == title)) Head.Mark(title);
    }

    /// The part being read: the last one whose title has come up to where parts land, or at the page's end the last one.
    private void MarkRead()
    {
        if (heads.Count == 0) return;
        string at = heads[0].title;
        bool end = VerticalOffset >= ScrollableHeight - 1;
        double shift = ScrollGlide.Shift(this); // mark the destination, not the lines still leaving it
        foreach (var (title, head) in heads)
            if (end || head.TranslatePoint(new Point(0, 0), this).Y - shift <= PartTop + ReadPast) at = title;
        Head.Mark(at);
    }
}
