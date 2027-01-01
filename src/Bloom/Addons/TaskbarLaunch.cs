using System;
using System.Diagnostics;

namespace Bloom.Addons;

/// The route checked at hand-over belongs to this start, even if another save has committed in the meantime.
/// A replacement or a crash retry reads the latest published choice.
internal sealed class TaskbarLaunch(AddonValues? values, TaskbarMode.Route? prepared = null, Func<AddonManifest?>? package = null) : IAddonLaunch
{
    private TaskbarMode.Route launched;
    internal TaskbarRun? Direct { get; private set; }

    // A missing standalone binary must fail in the selected route, never choose compatibility by accident.
    public bool StandIn => values is not null;

    public void Starting(string exe, bool retry)
    {
        if (values is not null) launched = !retry && prepared is { } route ? route : values.PublishedTaskbar;
        Direct = TaskbarRun.Pin(exe, package?.Invoke());
    }

    public void Launched(Process process) => Direct?.Launched(process);

    public void Ended()
    {
        Direct?.Dispose();
        Direct = null;
    }

    // After a timeout even a return to the original route needs a fresh process: the previous host
    // may already have acted on Stop. Never switch a runner bound to a different settings file.
    private TaskbarLaunch? Replacement(AddonValues saved, bool pending) =>
        ReferenceEquals(values, saved) && (pending || launched != saved.PublishedTaskbar)
            ? new TaskbarLaunch(saved, package: package) : null;

    internal static bool Switch(AddonRunner runner, AddonValues saved, Func<bool> stillWanted) =>
        runner.Replace((current, pending) => (current as TaskbarLaunch)?.Replacement(saved, pending), stillWanted);
}
