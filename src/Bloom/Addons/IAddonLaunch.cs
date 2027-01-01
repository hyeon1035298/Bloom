using System.Diagnostics;

namespace Bloom.Addons;

/// An add-on with a choice of hosts binds its settings and files to each process the runner starts.
internal interface IAddonLaunch
{
    bool StandIn { get; }
    void Starting(string exe, bool retry);

    /// The host of this start: the process the runner started, then the one already running that it handed over to.
    void Launched(Process process);
    void Ended();
}
