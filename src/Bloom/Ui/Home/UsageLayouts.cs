using System.Linq;
using Bloom.Core;

namespace Bloom.Ui;

/// The layouts of the home's AI usage (UsageLayout) as the settings file, the settings and 홈 편집 know them.
internal static class UsageLayouts
{
    /// In display order, default first.
    private static readonly (UsageLayout Layout, string Key)[] Known =
        [(UsageLayout.Auto, "auto"), (UsageLayout.Lines, "lines"), (UsageLayout.Beside, "beside")];

    public static UsageLayout[] All => [.. Known.Select(k => k.Layout)];

    /// The one the settings name now.
    public static UsageLayout Now => Of(Settings.Current.UsageLayout);

    /// The layout of a stored value: the first for anything that is none's key.
    public static UsageLayout Of(string? key) => Known.FirstOrDefault(k => k.Key == key, Known[0]).Layout;

    public static string Key(UsageLayout layout) => Known.First(k => k.Layout == layout).Key;

    public static string Name(UsageLayout layout) => layout switch
    {
        UsageLayout.Lines => Tr("한 줄씩", "One per line"),
        UsageLayout.Beside => Tr("나란히", "Side by side"),
        _ => Tr("자동", "Auto"),
    };

    public static void Set(UsageLayout layout)
    {
        Settings.Current.UsageLayout = Key(layout);
        Settings.Save();
    }

    /// A gauge for each limit, beside whichever layout.
    public static void SetEvery(bool on)
    {
        Settings.Current.UsageEveryLimit = on;
        Settings.Save();
    }
}
