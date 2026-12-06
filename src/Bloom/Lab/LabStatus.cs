namespace Bloom.Lab;

/// LabSession.Status: what a session is doing. A session found "running" at load belongs to a run that is gone.
internal static class LabStatus
{
    public const string New = "new";
    public const string Running = "running";
    public const string Done = "done";
    public const string Failed = "failed";
    public const string Stopped = "stopped";
}
