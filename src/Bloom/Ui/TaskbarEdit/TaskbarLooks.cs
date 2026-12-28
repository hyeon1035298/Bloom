using System.Collections.Generic;
using System.Linq;
using Bloom.Addons;

namespace Bloom.Ui;

/// 작업표시줄 꾸미기's finished looks: what is on the taskbar, put there in one go. They leave where the taskbar is, its
/// folders and its island alone.
internal static class TaskbarLooks
{
    /// The taskbar as it was when the editing began.
    public const string Now = "now";

    public const string Quiet = "quiet", Full = "full", Windows = "windows";

    private static readonly Dictionary<string, (string key, object value)[]> Values = new()
    {
        [Quiet] = [
            ("start.mode", "bloom"), ("usage.enabled", false), ("media.enabled", false),
            ("tray.hideVolume", true), ("tray.hideNetwork", true), ("tray.hideBattery", true), ("tray.hideMicrophone", true), ("tray.hideCopilot", true),
            ("tray.bell", "hidden"), ("tray.clock", "time"),
        ],
        [Full] = [
            ("start.mode", "bloom"), ("usage.enabled", true), ("media.enabled", true),
            ("tray.hideVolume", false), ("tray.hideNetwork", false), ("tray.hideBattery", false), ("tray.hideMicrophone", true), ("tray.hideCopilot", true),
            ("tray.bell", "shown"), ("tray.clock", "time"),
        ],
        [Windows] = [
            ("start.mode", "windows"), ("usage.enabled", false), ("media.enabled", false),
            ("tray.hideVolume", false), ("tray.hideNetwork", false), ("tray.hideBattery", false), ("tray.hideMicrophone", false), ("tray.hideCopilot", true),
            ("tray.bell", "shown"), ("tray.clock", "timeDate"),
            ("size.enabled", true), ("size.taskbarHeight", Middle.height), ("size.iconSize", Middle.icon), ("size.iconSpacing", Middle.spacing),
        ],
    };

    /// Windows' own sizes (크기's 보통).
    private static (string key, int height, int icon, int spacing) Middle => TaskbarMap.Sizes.First(s => s.key == "m");

    /// Every setting a look changes.
    public static IEnumerable<string> Keys => Values.Values.SelectMany(v => v.Select(x => x.key)).Distinct();

    /// Puts the look's settings in, those this add-on has.
    public static void Apply(string look, AddonSchema schema, AddonValues v)
    {
        foreach (var (key, value) in Values[look])
        {
            if (schema[key] is null) continue;
            switch (value)
            {
                case bool on:
                    v.Set(key, on);
                    break;
                case int n:
                    v.Set(key, n);
                    break;
                default:
                    v.Set(key, (string)value);
                    break;
            }
        }
    }

    /// The look the taskbar has now, Now when it is none of them.
    public static string Of(AddonSchema schema, AddonValues v) =>
        Values.FirstOrDefault(l => l.Value.All(x => schema[x.key] is null || x.value switch
        {
            bool on => v.Bool(x.key) == on,
            int n => v.Int(x.key) == n,
            _ => v.Text(x.key) == (string)x.value,
        })).Key ?? Now;
}
