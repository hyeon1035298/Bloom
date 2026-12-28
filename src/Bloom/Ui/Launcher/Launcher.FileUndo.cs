using System;
using System.Windows.Threading;
using Bloom.App;
using Bloom.Native;
using Bloom.Search;

namespace Bloom.Ui;

internal sealed partial class Launcher
{
    private static readonly TimeSpan UndoTime = TimeSpan.FromSeconds(8);
    private Action? undoFile;
    private bool typedSinceFile;

    public void ForgetFileUndo() => undoFile = null;

    internal bool TryUndoFile()
    {
        if (Mode is not (Mode.Root or Mode.Files or Mode.Captures) || Busy || typedSinceFile || undoFile is not { } undo) return false;
        undo();
        return true;
    }

    /// The folder picker closes the launcher. The notice there and Ctrl+Z on reopening share one receipt.
    public Action OfferUndo(Action reverse)
    {
        long until = Environment.TickCount64 + (long)UndoTime.TotalMilliseconds;
        var expiry = new DispatcherTimer { Interval = UndoTime };
        void Forget()
        {
            expiry.Stop();
            if (undoFile == Run) undoFile = null;
        }
        void Run()
        {
            bool valid = undoFile == Run && Environment.TickCount64 <= until;
            Forget();
            if (valid) reverse();
            else FileUndoResult(false);
        }
        typedSinceFile = false;
        undoFile = Run;
        expiry.Tick += (_, _) => Forget();
        expiry.Start();
        return Run;
    }

    public void ShowUndo(string text, Action reverse) =>
        toast.Say(text, Tr("되돌리기", "Undo") + "  Ctrl+Z", OfferUndo(reverse), UndoTime);

    public void FileResult(string text, FileUndo? undo, bool recycled = false)
    {
        ForgetFileUndo();
        if (undo is not null) ShowUndo(text, () => RestoreFile(undo));
        else if (recycled) toast.Say(text, Tr("휴지통", "Recycle Bin"), () => Launch.Open("shell:RecycleBinFolder"), UndoTime);
        else ShowToast(text);
    }

    public void RestoreFile(FileUndo undo) => FileUndoResult(undo.TryRestore());

    private void FileUndoResult(bool ok)
    {
        string result = ok ? Tr("완료", "Done") : Tr("파일 변경 없음", "File unchanged");
        if (IsShowing)
        {
            if (Mode == Mode.Captures) ReloadCaptures();
            else Refresh(false);
            ShowToast(result);
        }
        else Notices.Result(ok, Tr("되돌리기", "Undo"), result, null);
    }
}
