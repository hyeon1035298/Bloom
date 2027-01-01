using System;
using System.IO;
using System.Linq;
using System.Windows;

namespace Bloom.Clip;

/// The marks that keep a copy out of clipboard histories, Windows' own and other programs' (password managers set them).
/// Read from what is on the clipboard, and put on a text made from something that had them.
internal static class ClipMarks
{
    private const string NoMonitors = "ExcludeClipboardContentFromMonitorProcessing", NoViewers = "Clipboard Viewer Ignore",
        InHistory = "CanIncludeInClipboardHistory", InCloud = "CanUploadToCloudClipboard";

    /// Is this copy to stay out of histories?
    public static bool On(IDataObject d)
    {
        var formats = d.GetFormats(false);
        if (formats.Contains(NoMonitors, StringComparer.OrdinalIgnoreCase) || formats.Contains(NoViewers, StringComparer.OrdinalIgnoreCase)) return true;
        string? permission = Array.Find(formats, f => InHistory.Equals(f, StringComparison.OrdinalIgnoreCase));
        if (permission is null) return false;
        // A DWORD 0 opts out. An in-process data object can carry the value itself rather
        // than a stream. Don't take an unreadable permission for consent.
        return d.GetData(permission) switch
        {
            MemoryStream { Length: >= 4 } ms => BitConverter.ToUInt32(ms.ToArray(), 0) != 1,
            byte[] { Length: >= 4 } bytes => BitConverter.ToUInt32(bytes, 0) != 1,
            int n => n != 1,
            uint n => n != 1,
            _ => true,
        };
    }

    /// `text` for the clipboard with the marks: no history, no cloud sync, no monitor keeps it, and it pastes as any text.
    public static DataObject Marked(string text)
    {
        var data = new DataObject();
        data.SetData(DataFormats.UnicodeText, text);
        Mark(data);
        return data;
    }

    /// WPF itself handles copy and cut from a visible password or PIN. Mark the object before it leaves the field.
    public static void Protect(UIElement field) => DataObject.AddCopyingHandler(field, (_, e) => Mark(e.DataObject));

    private static void Mark(IDataObject data)
    {
        foreach (string mark in new[] { NoMonitors, InHistory, InCloud }) data.SetData(mark, new MemoryStream(new byte[4])); // a DWORD 0
    }
}
