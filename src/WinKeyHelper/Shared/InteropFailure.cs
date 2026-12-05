using System;

namespace Bloom.Native;

/// A native call that failed with an HRESULT, where the runtime's own COMException is reserved for the runtime to throw.
/// In Shared\ so the elevated helper's Task Scheduler calls (TaskService) throw it too.
/// The message names the step; HResult keeps the code for the log.
internal sealed class InteropFailure : Exception
{
    public InteropFailure(string message, int hr) : base(message) => HResult = hr;
}
