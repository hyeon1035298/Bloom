using System;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// A folder's path on one line. Too long for its place it is cut at its front, a whole folder at a time ("…\자료\메모"):
/// the last folders are what tells two files of one name apart. Measured again only in another width, so a list drawn
/// anew while one types pays for one more line of text per row and, where a path is cut, a few of its folders.
internal sealed class FolderText : Decorator
{
    private const string Left = "…"; // for what is cut

    private readonly TextBlock text;
    private readonly string path;
    private double whole = -1, cutFor = -1; // the path's own width; the width it is cut for (-1: it stands whole)

    /// `text`: made with the whole path, one line.
    public FolderText(TextBlock text)
    {
        this.text = text;
        path = text.Text;
        Child = text;
    }

    /// The words of a result's second line, `size` large: a folder that keeps its end, or a line cut at its end.
    public static FrameworkElement Of(Search.ResultItem item, double size)
    {
        var words = Theme.T(item.Subtitle ?? "", size, Theme.P.TextFaint);
        return item.FolderLine ? new FolderText(words) : words;
    }

    /// As many of the last folders of `path` as `room` has place for, at least one, each name whole; the path as it is
    /// where all of it fits. `width`: of a line.
    public static string Cut(string path, double room, Func<string, double> width)
    {
        if (width(path) <= room) return path;
        string? kept = null;
        for (int at = path.LastIndexOf('\\', Math.Max(0, path.Length - 2)); at > 0; at = path.LastIndexOf('\\', at - 1))
        {
            string end = Left + path[at..];
            if (kept is not null && width(end) > room) break;
            kept = end;
        }
        return kept ?? path;
    }

    /// The last two folders of `path`, whatever its room ("…\자료\메모"); the path as it is where it has no more, a
    /// share on the network ("\\server\share") among them.
    public static string End(string path)
    {
        int last = path.LastIndexOf('\\'), before = last > 0 ? path.LastIndexOf('\\', last - 1) : -1;
        return before > 1 ? Left + path[before..] : path;
    }

    protected override Size MeasureOverride(Size constraint)
    {
        if (whole < 0)
        {
            text.Measure(new Size(double.PositiveInfinity, constraint.Height));
            whole = text.DesiredSize.Width;
        }
        double room = whole <= constraint.Width ? -1 : constraint.Width;
        if (room != cutFor)
        {
            cutFor = room;
            text.Text = room < 0 ? path : Cut(path, room, line => TextWidth.Of(line, text.FontSize, text.FontWeight));
        }
        text.Measure(constraint);
        return text.DesiredSize;
    }
}
