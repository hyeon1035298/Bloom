using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;

namespace Bloom.Ui;

/// A file or address from another program. Bloom uses it in place: never ask the source to remove it.
/// Both DragOver and Drop need the result, not just the cursor while dragging.
internal static class IncomingDrop
{
    public static DragDropEffects Effect(DragDropEffects allowed) =>
        (allowed & DragDropEffects.Copy) != 0 ? DragDropEffects.Copy : allowed & DragDropEffects.Link;

    /// The source may no longer be there when Windows asks it for the data.
    public static object? Read(IDataObject data, string format)
    {
        try
        {
            return data.GetData(format);
        }
        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static bool HasFiles(IDataObject data)
    {
        try
        {
            return data.GetDataPresent(DataFormats.FileDrop);
        }
        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static string[]? Files(DragEventArgs e) =>
        Effect(e.AllowedEffects) != DragDropEffects.None && Read(e.Data, DataFormats.FileDrop) is string[] { Length: > 0 } paths ? paths : null;
}
