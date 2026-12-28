using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Bloom.Lab;

namespace Bloom.Ui;

/// One kind of job's screen on the AI chat window's lab side. The page round it (LabStudio) owns the top line, the rail
/// of jobs, the ask line and the columns' places; the view itself is the middle (its canvas), and gives what the left
/// column lists (Choices) and what the right one shows of what is chosen (Properties). Before the session has started
/// they are the start's: what goes in, its options and 시작; after, the result. Reopening a saved session shows the
/// result as it was left.
internal abstract class LabView : Grid, IDisposable
{
    protected LabView(LabSession session, ILabHost host)
    {
        Session = session;
        Host = host;
    }

    public LabSession Session { get; }

    protected ILabHost Host { get; }

    /// True once the job has been started (Session.Status is no longer LabStatus.New).
    public bool Started => Session.Status != LabStatus.New;

    /// What was put in before the start, as the top line names the job until it has a title; null while nothing was.
    public virtual string? InputName => null;

    /// The buttons at the right of the top line for this screen (다시 하기, 보고서 열기, 브라우저에서 열기); the page adds
    /// 보드로 보내기, the zoom and ⋯ after them. Asked again after Relayout.
    public virtual IReadOnlyList<FrameworkElement> BarTools => Array.Empty<FrameworkElement>();

    /// The canvas in the view's middle; null for a view without one.
    public virtual StudioStage? Stage => null;

    /// What the left column lists (before the start it stands under the tools); null for nothing.
    public virtual FrameworkElement? Choices => null;

    /// The right column's page; null leaves the column out.
    public virtual FrameworkElement? Properties => null;

    /// What is chosen, for the ask line's chip and the words sent to the AI.
    public virtual LabChosen? Chosen => null;

    /// The colour the eyedropper took on the canvas: true when it went to what is chosen.
    public virtual bool TakeColour(string hex) => false;

    /// What is chosen, listed or shown at the side changed: the page takes the parts in again.
    public event Action? Changed;

    protected void Touch() => Changed?.Invoke();

    /// True while the job runs (the ask line's send key is 정지 then).
    public abstract bool Busy { get; }

    /// Stops a run under way (정지, or the window closing); the session is saved as LabStatus.Stopped.
    public abstract void Stop();

    /// Starts the job with the inputs taken so far and the session's default options, as its 시작 would (a board card sent
    /// to the lab) → true when it started. False for a kind that asks before it runs (Type QA), or when what 시작 needs is
    /// not there yet.
    public virtual bool StartNow() => false;

    /// Text the ask line shows when empty; null hides the line (before the start).
    public virtual string? FollowUpHint => Started ? Tr("어떻게 바꿀까요", "What should change?") : null;

    /// The ask line's words (and attached files) for this result: the view asks the session's AI with the result as
    /// context, updates the result in place and returns the AI's short reply for the page to show above the line (null
    /// when there is nothing to say), or throws OperationCanceledException when stopped.
    public abstract Task<string?> FollowUp(string text, IReadOnlyList<string> files, CancellationToken ct);

    /// Files dropped on the window or pasted while this screen shows (a reference picture, a capture): true when taken.
    public virtual bool Accept(IReadOnlyList<string> files) => false;

    /// A web address handed to the screen (dropped or pasted on Extract Taste's home block): true when taken.
    public virtual bool AcceptAddress(string address) => false;

    /// Chooses one thing of the result, for a picture of the screen with something chosen; false when there is none.
    internal virtual bool ChooseForQa() => false;

    /// The screen goes: its run stops, its pictures and its 작업 기록 leave memory (once a step still running has ended).
    public void Dispose()
    {
        Stop();
        Stage?.Canvas.Let();
        Let();
        LabChat.Let(Session);
    }

    /// What this screen has to let go of besides its canvas, once, when it goes.
    protected virtual void Let() { }
}
