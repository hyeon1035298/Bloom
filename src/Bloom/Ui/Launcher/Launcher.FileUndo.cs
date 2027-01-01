using System;
using System.Windows.Threading;
using Bloom.App;
using Bloom.Native;
using Bloom.Search;

namespace Bloom.Ui;

internal sealed partial class Launcher
{
    private Action? takeBack; // the last step's way back, while there is one
    private bool typedSince; // … and the line was typed in after it: Ctrl+Z is the line's own again

    public void ForgetFileUndo() => takeBack = null;

    /// Ctrl+Z in a view something can be taken out of.
    internal bool TryUndo()
    {
        if (Mode is not (Mode.Root or Mode.Files or Mode.Captures or Mode.Notes or Mode.Timers or Mode.Calendar or Mode.Inbox or Mode.Clipboard or Mode.Group)
            || Busy || typedSince || takeBack is not { } back) return false;
        back();
        return true;
    }

    /// The folder picker closes the launcher. The notice there and Ctrl+Z on reopening share one receipt.
    public Action OfferUndo(Action reverse) => Offer(reverse, () => FileUndoResult(false));

    /// `late`: pressed when another step has taken its place or its time is over.
    private Action Offer(Action reverse, Action late)
    {
        long until = Environment.TickCount64 + (long)ToastCard.UndoTime.TotalMilliseconds;
        var expiry = new DispatcherTimer { Interval = ToastCard.UndoTime };
        void Forget()
        {
            expiry.Stop();
            if (takeBack == Run) takeBack = null;
        }
        void Run()
        {
            bool valid = takeBack == Run && Environment.TickCount64 <= until;
            Forget();
            if (valid) reverse();
            else late();
        }
        typedSince = false;
        takeBack = Run;
        expiry.Tick += (_, _) => Forget();
        expiry.Start();
        return Run;
    }

    /// Something left its list: `said`, and for a moment the way back (null: there was nothing to take out, and nothing is
    /// said).
    public void ShowUndo(string said, Action? back)
    {
        if (back is null) return;
        SayUndo(said, Offer(() =>
        {
            back();
            Refresh(true);
            ShowToast(Tr("완료", "Done"));
        }, () => { }));
    }

    private void SayUndo(string said, Action run) => toast.Say(said, Tr("되돌리기", "Undo") + "  Ctrl+Z", run, ToastCard.UndoTime);

    public void FileResult(string text, FileUndo? undo, bool recycled = false)
    {
        ForgetFileUndo();
        if (undo is not null) SayUndo(text, OfferUndo(() => RestoreFile(undo)));
        else if (recycled) toast.Say(text, Tr("휴지통", "Recycle Bin"), () => Launch.Open("shell:RecycleBinFolder"), ToastCard.UndoTime);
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
