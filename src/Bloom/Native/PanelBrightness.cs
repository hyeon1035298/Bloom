using System;
using System.Runtime.InteropServices;

namespace Bloom.Native;

/// The brightness of a built-in screen, which Windows offers to apps in WMI only. Through WMI's scripting objects, whose
/// names are looked up as they are called: its own interfaces would be a hundred lines for two calls on laptops.
internal static class PanelBrightness
{
    /// 0 to 100; null: there is no such screen, or Windows does not say.
    public static int? Read() => First("SELECT * FROM WmiMonitorBrightness WHERE Active=TRUE", screen => (int?)Math.Clamp((int)screen.CurrentBrightness, 0, 100));

    /// Windows takes the nearest of the steps the screen has.
    public static bool Set(int percent) => First("SELECT * FROM WmiMonitorBrightnessMethods WHERE Active=TRUE", screen =>
    {
        screen.WmiSetBrightness(0 /* at once */, (byte)percent);
        return (bool?)true;
    }) ?? false;

    private static T? First<T>(string query, Func<dynamic, T?> use) where T : struct
    {
        try
        {
            dynamic locator = Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator", throwOnError: true)!)!;
            // where there is no such screen it is a list of nothing, or of one null
            foreach (dynamic? found in locator.ConnectServer(".", @"root\WMI").ExecQuery(query)) return found is null ? null : use(found);
            return null;
        }
        catch (Exception e) when (e is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or UnauthorizedAccessException)
        {
            Core.Log.Error("built-in screen", e);
            return null;
        }
    }
}
