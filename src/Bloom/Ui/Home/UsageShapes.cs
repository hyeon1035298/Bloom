using System.Linq;
using Bloom.Core;

namespace Bloom.Ui;

/// The shapes of the home's AI usage (UsageShape) as the settings file, the settings and 홈 편집 know them.
internal static class UsageShapes
{
    /// In display order, default first. Settings.Load moves the old ruler to the shared gauge
    /// only when the file has no separate gauge choice.
    private static readonly (UsageShape Shape, string Key)[] Known =
        [(UsageShape.Gauge, "gauge"), (UsageShape.Number, "number"), (UsageShape.Edge, "edge")];

    public static UsageShape[] All => [.. Known.Select(k => k.Shape)];

    /// The one the settings name now.
    public static UsageShape Now => Of(Settings.Current.UsageShape);

    /// The shape of a stored value: the first for anything that is none's key.
    public static UsageShape Of(string? key) => Known.FirstOrDefault(k => k.Key == key, Known[0]).Shape;

    public static string Key(UsageShape shape) => Known.First(k => k.Shape == shape).Key;

    public static string Name(UsageShape shape) => shape switch
    {
        UsageShape.Number => Tr("큰 숫자", "Large numbers"),
        UsageShape.Edge => Tr("테두리 게이지", "Edge gauge"),
        _ => Tr("게이지", "Gauge"),
    };

    public static void Set(UsageShape shape)
    {
        Settings.Current.UsageShape = Key(shape);
        Settings.Save();
    }
}
