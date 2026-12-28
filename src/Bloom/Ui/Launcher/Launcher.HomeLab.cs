using System.Collections.Generic;
using System.Windows;
using Bloom.App;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// 디자인 실험실's kind blocks on the home (App\Engine\Engine.HomeLab.cs): their drop row takes the files its experiment
/// takes dropped on it (Extract Taste also a web address dragged from a browser), and, while it is the selected row,
/// Ctrl+V of copied files, a copied picture or (Extract Taste) a copied web address written with http(s)://. Either opens
/// a new experiment of its kind with them in the lab (Host.SendToLab, as Bloom Lens' 실험실로 보내기). Any other Ctrl+V,
/// and every one with another row selected, goes to the search line as ever: the home shows only while it is empty, so
/// typing never meets this.
internal sealed partial class Launcher
{
    private Row LabDropRow(ResultItem item, LabHomeBlocks.Drop drop)
    {
        var row = Row.DropTile(item);
        row.Margin = new Thickness(0); // its block stands it in from the sides
        row.AllowDrop = true;
        void Over(DragEventArgs e)
        {
            e.Effects = LabInput(e.Data, drop.Kind) is not (null, null) ? IncomingDrop.Effect(e.AllowedEffects) : DragDropEffects.None;
            row.Light(e.Effects != DragDropEffects.None);
            e.Handled = true; // not the launcher's own drop (files for the AI chat)
        }
        row.DragEnter += (_, e) => Over(e);
        row.DragOver += (_, e) => Over(e);
        row.DragLeave += (_, _) => row.Light(false);
        row.Drop += (_, e) =>
        {
            row.Light(false);
            e.Handled = true;
            var (files, address) = LabInput(e.Data, drop.Kind);
            e.Effects = files is not null || address is not null ? IncomingDrop.Effect(e.AllowedEffects) : DragDropEffects.None;
            if (e.Effects != DragDropEffects.None) host.SendToLab(drop.Kind, files, address);
        };
        return row;
    }

    /// What a drop row of `kind` takes from dragged data: the files when its experiment takes them, else (Extract Taste)
    /// a web address; neither: (null, null).
    private static (IReadOnlyList<string>? files, string? address) LabInput(IDataObject data, LabKind kind)
    {
        if (IncomingDrop.Read(data, DataFormats.FileDrop) is string[] files) return LabHomeBlocks.Takes(kind, files) ? (files, null) : (null, null);
        if (kind == LabKind.Taste && IncomingDrop.Read(data, DataFormats.UnicodeText) is string text && LabHomeBlocks.Address(text) is { } address) return (null, address);
        return (null, null);
    }

    /// Ctrl+V on the home with a drop row selected: copied files or a picture (Extract Taste: or a web address) to a new
    /// experiment of its kind → true when taken. Files its experiment does not take are said so, and not pasted as text.
    private bool PasteToLab()
    {
        if (Mode != Mode.Root || box.Text.Length > 0 || Selected?.Data is not LabHomeBlocks.Drop drop) return false;
        if (ChatAttach.FromClipboard() is { } files)
        {
            if (LabHomeBlocks.Takes(drop.Kind, files)) host.SendToLab(drop.Kind, files);
            else ShowToast(Tr("이 화면에 넣을 수 없는 파일입니다", "These files cannot be used here"));
            return true;
        }
        if (drop.Kind != LabKind.Taste) return false;
        string? text = null;
        try
        {
            if (Clipboard.ContainsText()) text = Clipboard.GetText();
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return false; // another program holds the clipboard: the search line tries as it would
        }
        if (LabHomeBlocks.Address(text) is not { } address) return false;
        host.SendToLab(drop.Kind, null, address);
        return true;
    }
}
