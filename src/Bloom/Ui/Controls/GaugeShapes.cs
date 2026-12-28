using System.Linq;
using Bloom.Core;

namespace Bloom.Ui;

/// 설정 > 일반 > 모양 > 게이지 모양: the shapes of a gauge as the settings file and the settings know them. The add-ons read the
/// same key of the file.
internal static class GaugeShapes
{
    /// In the order they are offered in; the first is the one Bloom starts with.
    private static readonly (GaugeShape Shape, string Key)[] Known = [(GaugeShape.Line, "line"), (GaugeShape.Ruler, "ruler")];

    public static GaugeShape[] All => [.. Known.Select(k => k.Shape)];

    /// The one the settings name now.
    public static GaugeShape Now => Of(Settings.Current.GaugeShape);

    /// The shape of a stored value: the first for anything that is none's key.
    public static GaugeShape Of(string? key) => Known.FirstOrDefault(k => k.Key == key, Known[0]).Shape;

    public static string Key(GaugeShape shape) => Known.First(k => k.Shape == shape).Key;

    public static string Name(GaugeShape shape) => shape == GaugeShape.Ruler ? Tr("눈금자", "Ruler") : Tr("가는 선", "Thin line");
}
