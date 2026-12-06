using System.Windows;

namespace Bloom.Ui;

/// The Windows file pickers the lab's screens open: one file to take in, and where to save one.
internal static class LabFileDialog
{
    /// One file of `filter` ("words|*.a;*.b"); null when cancelled.
    public static string? Open(Window? owner, string title, string filter)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Title = title, Filter = filter };
        return dlg.ShowDialog(owner) == true ? dlg.FileName : null;
    }

    /// Where to save a PNG named `fileName` (in `folder` when given); null when cancelled.
    public static string? SavePng(Window owner, string title, string fileName, string? folder = null)
    {
        var dlg = new Microsoft.Win32.SaveFileDialog { Title = title, FileName = fileName, Filter = "PNG|*.png", DefaultExt = ".png" };
        if (folder is not null) dlg.InitialDirectory = folder;
        return dlg.ShowDialog(owner) == true ? dlg.FileName : null;
    }
}
