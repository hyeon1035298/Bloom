using System.Collections.Generic;
using System.Windows;
using System.Windows.Threading;
using Bloom.App;
using Bloom.Lab;

namespace Bloom.Ui;

/// Files and pictures for the AI chat: Ctrl+O (or 더보기 > 파일 첨부), Ctrl+V of copied files or a copied picture, or
/// dropping files on the launcher. They wait under the conversation until the next message takes them along.
internal sealed partial class Launcher
{
    private readonly List<string> attachedFiles = new();
    private DropStrip? dropStrip;
    private DispatcherOperation? leavingStrip;

    public IReadOnlyList<string> AttachedFiles => attachedFiles;

    private void WireAttachments()
    {
        AllowDrop = true;
        WireDragOut();
        PreviewDragEnter += (_, e) =>
        {
            leavingStrip?.Abort();
            leavingStrip = null;
            if (!RowDragOut.Active && Mode != Mode.Board && dropStrip is null && IncomingDrop.HasFiles(e.Data) && IncomingDrop.Files(e) is { } paths) ShowDropStrip(paths);
            Refuse(e);
        };
        PreviewDragOver += (_, e) => Refuse(e);
        PreviewDragLeave += (_, _) => Leave();
        PreviewDrop += (_, e) =>
        {
            Refuse(e);
            // Keep the route to the window intact through Drop, even when animations are off.
            if (e.Handled) HideDropStrip();
            else Leave();
        };
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) HideDropStrip();
        };
        DragOver += (_, e) =>
        {
            // what the board has no use for goes nowhere
            e.Effects = Mode != Mode.Board && IncomingDrop.HasFiles(e.Data) ? IncomingDrop.Effect(e.AllowedEffects) : DragDropEffects.None;
            e.Handled = true;
        };
        Drop += (_, e) =>
        {
            e.Effects = DragDropEffects.None;
            if (Mode != Mode.Board && IncomingDrop.Files(e) is { } paths && TakeDrop(null, paths)) e.Effects = IncomingDrop.Effect(e.AllowedEffects);
            e.Handled = true;
        };

        // Crossing from one child to another raises Leave and Enter together. Esc raises only Leave.
        void Leave()
        {
            if (dropStrip is not null) leavingStrip ??= Dispatcher.InvokeAsync(HideDropStrip, DispatcherPriority.Input);
        }

        // A row dragged back from this window and folders alone go nowhere, even over a home's drop row.
        void Refuse(DragEventArgs e)
        {
            if (!RowDragOut.Active && dropStrip is not { FoldersOnly: true }) return;
            e.Effects = DragDropEffects.None;
            e.Handled = true;
        }
    }

    private bool TakeDrop(LabKind? kind, IReadOnlyList<string> paths)
    {
        if (kind is { } lab)
        {
            var files = DropStrip.FilesIn(paths);
            if (!DropStrip.Takes(lab, files)) return false;
            host.SendToLab(lab, files);
            return true;
        }
        int before = Mode == Mode.Chat ? attachedFiles.Count : 0;
        Attach(paths);
        return attachedFiles.Count > before;
    }

    internal DropStrip ShowDropStrip(IReadOnlyList<string> paths, int lit = -1)
    {
        dropStrip = new DropStrip(paths, TakeDrop, lit);
        dropStrip.Enter(layout);
        return dropStrip;
    }

    internal void HideDropStrip()
    {
        leavingStrip?.Abort();
        leavingStrip = null;
        dropStrip?.Leave(layout);
        dropStrip = null;
    }

    /// Files to send with the next message; outside a conversation the last one (or a new one) opens with them.
    public void Attach(IEnumerable<string> paths)
    {
        if (Mode != Mode.Chat) ShowChat(thread ?? host.Chats.New());
        int skipped = ChatAttach.Add(attachedFiles, paths);
        if (skipped > 0) ShowToast(ChatAttach.Skipped(skipped));
        AttachmentsChanged();
    }

    public void Unattach(string path)
    {
        attachedFiles.Remove(path);
        AttachmentsChanged();
    }

    private void AttachmentsChanged()
    {
        HoldFolder();
        chat.ShowPending(attachedFiles, Unattach);
        UpdateChrome();
        FocusBox();
    }

    /// Ctrl+O: the Windows file picker, several at once.
    public void PickFiles()
    {
        if (ChatAttach.Pick(this) is { } files) Attach(files);
        else FocusBox();
    }

    /// Ctrl+V in a conversation: copied files, or a copied picture (saved as a PNG first); plain text pastes as usual.
    private bool PasteAttachment()
    {
        if (ChatAttach.FromClipboard() is not { } files) return false;
        Attach(files);
        return true;
    }
}
