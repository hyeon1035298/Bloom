using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Bloom.Native;

namespace Bloom.Addons;

/// The host chooses its taskbar at launch. A legacy manifest has no selector, even when a newer
/// version left a mode in the user's settings. Only an explicit Windows choice opts into compatibility.
internal static class TaskbarMode
{
    public const string Key = "taskbar.mode";
    public const string Standalone = "own", Compatibility = "windows";

    internal enum Route { Legacy, Windows, Own, Native }

    public static bool Supported(AddonSchema schema) =>
        schema[Key] is { Type: "choice", File: null } mode &&
        mode.Options.Any(o => o.Value == Standalone) && mode.Options.Any(o => o.Value == Compatibility);

    public static Route Read(AddonSchema schema, JsonObject values)
    {
        if (!Supported(schema)) return Route.Legacy;
        if (values[Key] is JsonValue mode && mode.TryGetValue(out string? choice) && choice == Compatibility) return Route.Windows;
        var enabled = values["pill.enabled"] ?? schema["pill.enabled"]?.Default;
        return enabled?.GetValueKind() == JsonValueKind.False || AddonSchema.Int(enabled) == 0 ? Route.Native : Route.Own;
    }

    /// An existing host can take over a new Bloom only if it is serving the same kind of bar.
    public static bool Matches(Route route, HostState host) =>
        host.Phase == AddonProtocol.PhaseRunning && route == (host.Reason switch
        {
            AddonProtocol.ReasonOwn => Route.Own,
            AddonProtocol.ReasonNative => Route.Native,
            _ => Route.Windows, // includes the compatibility path's stand-in
        });

    /// Both the current selection and the live host must agree: a switch may still be saving or stopping.
    public static bool WindowsHost(Route route, AddonStatus status) =>
        route is Route.Legacy or Route.Windows &&
        status is { State: AddonState.Running, Note: RunningNote.None or RunningNote.Ported or RunningNote.Degraded };

    public static bool OwnHost(Route route, AddonStatus status) =>
        route == Route.Own && status is { State: AddonState.Running, Note: RunningNote.Own };

    // The compatibility fallback owns its windows but not the independent bar's folder commands.
    public static bool PillHost(Route route, AddonStatus status) => OwnHost(route, status) ||
        route is Route.Windows or Route.Legacy && status is { State: AddonState.Running, Note: RunningNote.StandIn };

    public static bool CanUseWindowsHost(AddonValues values)
    {
        if (!AddonHub.Offered) return false;
        var route = values.TaskbarRoute;
        if (route is Route.Own or Route.Native) return false;
        var taskbar = AddonHub.Taskbar;
        return taskbar.On && taskbar.QaStatus is null && ReferenceEquals(taskbar.Values, values) && WindowsHost(route, taskbar.Status());
    }

    // Hosts with a mode selector own the temporary Windows change and its recovery record.
    // Undo for those hosts restores just the saved settings, never a stale Windows snapshot.
    private static bool LegacyTaskbar(AddonValues values) =>
        values.TaskbarRoute == Route.Legacy && CanUseWindowsHost(values);

    public static bool? ReadAutoHide(AddonValues values) => LegacyTaskbar(values) ? SystemControl.TaskbarAutoHide : null;

    public static bool SetAutoHide(AddonValues values, bool on) => LegacyTaskbar(values) && SystemControl.SetTaskbarAutoHide(on);
}
