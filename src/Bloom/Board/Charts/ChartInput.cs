using System;
using System.Collections.Generic;
using Bloom.Board.OpenUi;

namespace Bloom.Board.Charts;

/// Reads a component's evaluated props the way the layouts need them. A value that is not what a prop expects reads as
/// empty (no labels, no series, a missing number), never as an error: the library already validated the program, and a
/// layout draws what it is given.
internal static class ChartInput
{
    private static readonly IReadOnlyDictionary<string, OpenUiValue> NoProps = new Dictionary<string, OpenUiValue>(StringComparer.Ordinal);

    /// The props of a component node, or the fields of an object (a series given as `{ category, values }`); none for
    /// anything else.
    public static IReadOnlyDictionary<string, OpenUiValue> Props(OpenUiValue value) => value.Kind switch
    {
        OpenUiValueKind.Node => value.Node!.Props,
        OpenUiValueKind.Object => value.Fields,
        _ => NoProps,
    };

    /// The prop `name`, Null when absent.
    public static OpenUiValue Get(IReadOnlyDictionary<string, OpenUiValue> props, string name) =>
        props.TryGetValue(name, out var value) ? value : OpenUiValue.Null;

    /// The items of an array value; none for anything else.
    public static IReadOnlyList<OpenUiValue> Items(OpenUiValue value) => value.Kind == OpenUiValueKind.Array ? value.Items : [];

    /// True for a number that is finite.
    public static bool IsNumber(OpenUiValue value) => value.Kind == OpenUiValueKind.Number && double.IsFinite(value.Number);

    /// The number, with -0 as 0; null for anything that is not a finite number.
    public static double? Number(OpenUiValue value) => IsNumber(value) ? ChartGeometry.Clean(value.Number) : null;

    /// The text of a value as JavaScript's String(x ?? "") gives it.
    public static string Text(OpenUiValue value) => value.IsNull ? "" : OpenUiCoercion.ToJsString(value);

    /// True when the prop is the string `expected`.
    public static bool Is(IReadOnlyDictionary<string, OpenUiValue> props, string name, string expected) =>
        Get(props, name).AsString() == expected;

    /// An axis name: the text when it has any non-blank character, else "".
    public static string AxisTitle(OpenUiValue value) =>
        value.AsString() is { } text && OpenUiCoercion.JsTrim(text).Length > 0 ? text : "";

    /// The first `limit` labels as text.
    public static List<string> Labels(OpenUiValue raw, int limit)
    {
        var items = Items(raw);
        int n = Math.Min(limit, items.Count);
        var labels = new List<string>(n);
        for (int i = 0; i < n; i++) labels.Add(Text(items[i]));
        return labels;
    }

    /// The first `seriesLimit` series, each with a value for each of `labelCount` labels (null where it has none).
    public static List<ChartSeriesData> Series(OpenUiValue raw, int seriesLimit, int labelCount)
    {
        var items = Items(raw);
        int count = Math.Min(seriesLimit, items.Count);
        var list = new List<ChartSeriesData>(count);
        for (int k = 0; k < count; k++)
        {
            var props = Props(items[k]);
            var values = Items(Get(props, "values"));
            var read = new double?[labelCount];
            for (int i = 0; i < labelCount; i++) read[i] = i < values.Count ? Number(values[i]) : null;
            list.Add(new ChartSeriesData(Text(Get(props, "category")), read));
        }
        return list;
    }
}
