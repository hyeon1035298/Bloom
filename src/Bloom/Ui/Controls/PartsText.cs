using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// A small line made of parts, the most important first: only as many as its place has room for, each of them whole. One
/// part alone that is wider than that goes on in a second line, and only what is longer still is cut.
internal sealed class PartsText : Decorator
{
    /// In less room than this nothing is shown: two lines of a few letters say nothing.
    private const double Least = 72;

    private readonly TextBlock text;
    private readonly double line;
    private IReadOnlyList<string> parts = [];

    /// `text`: how the words are drawn; `line`: the height of one of two lines.
    public PartsText(TextBlock text, double line)
    {
        this.text = text;
        this.line = line;
        text.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        Child = text;
    }

    /// `parts` follow one another as they are, whatever parts them from the one before at their start.
    public void Say(params IReadOnlyList<string> parts)
    {
        this.parts = parts;
        InvalidateMeasure();
    }

    /// All that is said, shown or not.
    public string Whole => string.Concat(parts);

    /// The first of `parts` that stand in `room` together, at least one.
    public static string Fitting(IReadOnlyList<string> parts, double room, Func<string, double> width)
    {
        string kept = parts.Count > 0 ? parts[0] : "";
        for (int i = 1; i < parts.Count && width(kept + parts[i]) <= room; i++) kept += parts[i];
        return kept;
    }

    protected override Size MeasureOverride(Size constraint)
    {
        double Width(string words) => Math.Ceiling(TextWidth.Of(words, text.FontSize, text.FontWeight));
        string shown = constraint.Width < Least ? "" : Fitting(parts, constraint.Width, Width);
        bool two = Width(shown) > constraint.Width;
        text.Text = two ? Core.Hangul.KeepAll(shown) : shown;
        text.TextWrapping = two ? TextWrapping.Wrap : TextWrapping.NoWrap;
        text.LineHeight = two ? line : double.NaN;
        text.MaxHeight = two ? 2 * line : double.PositiveInfinity;
        text.Measure(constraint);
        return text.DesiredSize;
    }
}
