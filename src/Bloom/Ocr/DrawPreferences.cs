using System;
using System.Windows.Threading;
using Bloom.Core;

namespace Bloom.Ocr;

/// Values copied on the caller thread; the drawing dispatcher never accesses mutable application settings. QuickSave
/// (캡처 바로 저장) is only read here: the settings page changes it, so Save leaves it. ToolsOpen: 그리기 was last left
/// open (its button; a stroke or a key that opens it doesn't count).
internal sealed record DrawPreferences(string Tool, int PenColor, int MarkColor, int PenSize, int MarkSize, bool QuickSave = false, bool ToolsOpen = false)
{
    public static DrawPreferences Capture()
    {
        var s = Settings.Current;
        return new(s.DrawTool, s.DrawPenColor, s.DrawMarkColor, s.DrawPenSize, s.DrawMarkSize, s.CaptureQuickSave, s.DrawToolsOpen);
    }

    public void Save()
    {
        var s = Settings.Current;
        s.DrawTool = Tool;
        s.DrawPenColor = PenColor;
        s.DrawMarkColor = MarkColor;
        s.DrawPenSize = PenSize;
        s.DrawMarkSize = MarkSize;
        s.DrawToolsOpen = ToolsOpen;
        Settings.Save();
    }

    public static Action<DrawPreferences> PersistOn(Dispatcher owner, Action<DrawPreferences> save) => changed =>
    {
        if (!owner.HasShutdownStarted)
            owner.BeginInvoke(() => save(changed), DispatcherPriority.Normal);
    };
}
