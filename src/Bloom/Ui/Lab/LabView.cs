using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Bloom.Lab;

namespace Bloom.Ui;

/// One experiment kind's screen on the AI chat window's lab side (direction A: one centred column in a maximized
/// window). The window (the shell) owns the side list, the bar's title, the kind cards of 새 실험 and the composer under
/// the result; the view owns everything between them. Before the session has started the view shows its start panel
/// (inputs, options, 반복 횟수, 시작); after, its result. Reopening a saved session shows the result as it was left.
internal abstract class LabView : Grid, IDisposable
{
    protected LabView(LabSession session, ILabHost host)
    {
        Session = session;
        Host = host;
    }

    public LabSession Session { get; }

    protected ILabHost Host { get; }

    /// True once the experiment has been started (Session.Status is no longer LabStatus.New).
    public bool Started => Session.Status != LabStatus.New;

    /// The buttons at the right of the window's bar for this screen (다시 하기, 보고서 열기, 브라우저로 열기, 이미지 바꾸기);
    /// the shell adds ⋯ (이름 바꾸기, 지우기) after them. Asked again after Relayout.
    public virtual IReadOnlyList<FrameworkElement> BarTools => Array.Empty<FrameworkElement>();

    /// The page margins the view keeps around its start panel when it stands alone; under 새 실험's kind cards the shell
    /// takes them back so the panel's edges line up with the cards'.
    public virtual Thickness StartInset => new();

    /// True while the experiment runs (the shell disables the composer's send and offers 중지).
    public abstract bool Busy { get; }

    /// Stops a run under way (중지, or the window closing); the session is saved as LabStatus.Stopped.
    public abstract void Stop();

    /// Starts the experiment with the inputs taken so far and the session's default options, as its 시작 would (a board
    /// card sent to the lab) → true when it started. False for a kind that asks before it runs (Type QA), or when what
    /// 시작 needs is not there yet.
    public virtual bool StartNow() => false;

    /// Text the composer under the result shows when empty; null hides the composer (before the start).
    public virtual string? FollowUpHint => Started ? Tr("이 결과로 AI에게 시킬 일…", "Ask the AI about this result…") : null;

    /// The composer's words (and attached files) for this result: the view asks the session's AI with the result as
    /// context, updates the result in place and returns the AI's short reply for the shell to show above the composer
    /// (null when there is nothing to say), or throws OperationCanceledException when stopped.
    public abstract Task<string?> FollowUp(string text, IReadOnlyList<string> files, CancellationToken ct);

    /// Files dropped on the window or pasted while this screen shows (a reference picture, a capture): true when taken.
    public virtual bool Accept(IReadOnlyList<string> files) => false;

    /// A web address handed to the screen (dropped or pasted on Extract Taste's home block): true when taken.
    public virtual bool AcceptAddress(string address) => false;

    /// The screen goes: its run stops and its 실험 채팅 leaves memory (once a step still running has ended).
    public void Dispose()
    {
        Stop();
        LabChat.Let(Session);
    }
}
