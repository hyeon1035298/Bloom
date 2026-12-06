using Bloom.Lab;

namespace Bloom.Ui;

/// The screen for a session's kind.
internal static class LabViews
{
    public static LabView Create(LabSession session, ILabHost host) => session.Kind switch
    {
        LabKind.ImagePrompt => new ImagePromptView(session, host),
        LabKind.TypeQa => new TypeQaLabView(session, host),
        LabKind.Taste => new TasteView(session, host),
        LabKind.Frames => new FramesView(session, host),
        _ => new PendingLabView(session, host),
    };
}
