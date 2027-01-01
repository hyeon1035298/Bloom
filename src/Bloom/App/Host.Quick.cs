using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Native;

namespace Bloom.App;

/// Where AI 빠른 동작 stands: the text it works on, the action running or done, its answer.
internal sealed class QuickState
{
    public string Source = "";
    public bool FromSelection; // taken from a selection (the answer can replace it) or from the clipboard
    public bool Secret; // the text came from a copy that stays out of clipboard histories: so does the answer
    public IntPtr Target; // the window the text came from: where 바꿔 넣기 / 붙여넣기 goes
    public string? Action; // the QuickActions key, "custom", or "mine" (Mine)
    public string? Custom; // the user's own words for "custom"
    public Bloom.Search.UserCommand? Mine; // the 내 AI 명령 for "mine"
    public string? Progress; // a macro's step running now: "2/3"
    public string? Result, Error;
    public bool Busy;
    private CancellationTokenSource? active;

    // One action owns both the wait for the selection and the answer. A replacement cancels
    // that wait too; each caller releases only its own source when it is done using it.
    public CancellationTokenSource Begin()
    {
        var previous = active;
        var next = active = new CancellationTokenSource();
        previous?.Cancel();
        return next;
    }

    public void End(CancellationTokenSource source)
    {
        if (active == source) active = null;
        source.Dispose();
    }

    public void Cancel() => active?.Cancel();

    public string ActionTitle => Action switch
    {
        "custom" => Custom ?? "",
        "mine" => Mine?.Name ?? "",
        _ => QuickActions.Find(Action ?? "") is { } a ? QuickActions.Title(a) : "",
    };

    /// An AI command that needs no text: it runs with nothing selected or copied.
    public bool NoSource => Action == "mine" && Mine?.Input == Bloom.Search.AiInput.None;
}

/// AI 빠른 동작: the hotkey copies the selection of the window in front (or takes what is on the clipboard),
/// the launcher lists the actions, the answer can go back over the selection.
internal sealed partial class Host
{
    public QuickState Quick { get; } = new();

    /// From the hotkey (`selection`: Ctrl+C into the window in front first) or the 명령 (the clipboard as it is).
    public void StartQuick(bool selection) => StartQuick(selection ? Bloom.Search.AiInput.Selection : Bloom.Search.AiInput.Clipboard, null);

    /// A saved command starts its run as soon as its own input is ready.
    public void StartAiCommand(Bloom.Search.UserCommand c) => StartQuick(c.Input, c);

    private async void StartQuick(string input, Bloom.Search.UserCommand? command)
    {
        if (Quitting) return;
        var request = Quick.Begin();
        try
        {
            if (command is not null && input == Bloom.Search.AiInput.Selection && Window.IsShowing)
            {
                Window.Dismiss();
                await Task.Delay(80, request.Token); // the window before it is in front again
            }
            await Take(input, request.Token);
            if (request.IsCancellationRequested || Quitting) return;
            Quick.Mine = command;
            Quick.Action = command is null ? null : "mine";
            Quick.Custom = Quick.Result = Quick.Error = Quick.Progress = null;
            Quick.Busy = false;
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
            return;
        }
        finally
        {
            Quick.End(request);
        }
        // A saved command can also start from another command. Show the choices first for a
        // private copy rather than sending it to a provider on the strength of that shortcut.
        if (command is null || Quick.Secret || (Quick.Source.Length == 0 && !Quick.NoSource)) OpenView(Mode.Quick);
        else RunQuick("mine");
    }

    /// Fills the text the view works on: `input` is an AiInput.
    private async Task Take(string input, CancellationToken ct)
    {
        bool selection = input == Bloom.Search.AiInput.Selection;
        IntPtr target = selection ? Win32.GetForegroundWindow() : Clipboard.LastForeground;
        _ = Win32.GetWindowThreadProcessId(target, out uint pid);
        if (pid == Environment.ProcessId) target = Clipboard.LastForeground; // Bloom itself was in front
        string? text = null;
        bool fromSelection = false, secret = false;
        if (selection && target != IntPtr.Zero)
        {
            (text, secret) = await CopySelection(target, ct);
            ct.ThrowIfCancellationRequested();
            fromSelection = text is not null;
        }
        if (text is null && input != Bloom.Search.AiInput.None) (text, secret) = ClipboardText(allowPrivate: !selection);
        ct.ThrowIfCancellationRequested();
        Quick.Source = text?.Trim() ?? "";
        Quick.Secret = secret;
        Quick.FromSelection = fromSelection;
        Quick.Target = target;
    }

    /// Ctrl+C into `target` once the hotkey's own keys are up; the copy, or null when nothing was selected
    /// (the clipboard did not change within half a second).
    private async Task<(string? text, bool secret)> CopySelection(IntPtr target, CancellationToken ct)
    {
        if (Demo.On) return (null, false);
        for (int i = 0; i < 40 && Win32.ModifiersDown(); i++) await Task.Delay(20, ct);
        ct.ThrowIfCancellationRequested();
        uint before = GetClipboardSequenceNumber();
        Win32.SetForegroundWindow(target);
        if (Win32.GetForegroundWindow() != target || Win32.ModifiersDown()) return (null, false);
        Win32.SendChord(0x11, 0x43); // Ctrl+C
        for (int i = 0; i < 25; i++)
        {
            await Task.Delay(20, ct);
            if (GetClipboardSequenceNumber() != before)
            {
                await Task.Delay(30, ct); // the app may put several formats one after another
                return ClipboardText() is { text.Length: > 0 } copied ? copied : (null, false);
            }
        }
        return (null, false);
    }

    /// `secret`: a copy that stays out of clipboard histories (ClipboardHistory.TextNow).
    private (string? text, bool secret) ClipboardText(bool allowPrivate = true)
    {
        for (int i = 0; i < 5; i++)
            try
            {
                return (Clipboard.TextNow(out bool secret, allowPrivate), secret);
            }
            catch (COMException)
            {
                Thread.Sleep(30); // another app holds the clipboard for a moment
            }
        return (null, false);
    }

    /// Runs an action (or the user's own words) on the text; the launcher shows it working, then the answer.
    /// "mine" runs Quick.Mine (내 AI 명령) with the chat's model, step by step; the rest use the translation engine's.
    public async void RunQuick(string action, string? custom = null)
    {
        if (Quitting) return;
        Quick.Action = action;
        if (Quick.Source.Length == 0 && !Quick.NoSource) return;
        var cts = Quick.Begin();
        Quick.Custom = custom;
        Quick.Result = Quick.Error = Quick.Progress = null;
        Quick.Busy = true;
        string? text, error;
        try
        {
            if (action == "mine" && Quick.Mine is { } mine)
            {
                if (!Window.IsShowing || Window.Mode != Mode.Quick) OpenView(Mode.Quick); // from a shortcut: the run shows at once
                else Later();
                (text, error, _) = await AiCommandRun.RunAsync(mine, Quick.Source, Bloom.Search.UserCommands.Current.Items, (i, n) =>
                {
                    if (cts.IsCancellationRequested) return;
                    Quick.Progress = n > 1 ? $"{i}/{n}" : null;
                    Later();
                }, cts.Token);
                if (!cts.IsCancellationRequested) Usage.Touch("my:" + mine.Id);
            }
            else
            {
                Later();
                string provider = Translator.Provider();
                (text, error) = await OneShot.Ask(QuickActions.System(action, custom, Quick.Source), Quick.Source, provider, Translator.Model(provider), Translator.Effort(provider), "quick", cts.Token);
            }
        }
        catch (Exception e)
        {
            if (cts.IsCancellationRequested) return;
            Log.Error("quick", e);
            text = error = null;
        }
        finally
        {
            Quick.End(cts);
        }
        if (cts.IsCancellationRequested || Quitting) return;
        Quick.Progress = null;
        Quick.Busy = false;
        Quick.Result = text;
        Quick.Error = text is null ? error ?? Tr("응답이 없습니다. 다시 시도하세요", "No response. Try again") : null;
        Log.Write($"quick: {action} → {(text is null ? "error" : text.Length + " chars")}");
        // the answer comes back in front even if the launcher was closed while it worked
        if (!Window.IsShowing || Window.Mode != Mode.Quick) OpenView(Mode.Quick);
        else Later();
    }

    /// A 내 AI 명령 picked in the AI 빠른 동작 list: it works on the text already there.
    public void RunMineOn(Bloom.Search.UserCommand c)
    {
        Quick.Mine = c;
        RunQuick("mine");
    }

    public void CancelQuick()
    {
        Quick.Cancel();
        Quick.Busy = false;
        Quick.Action = null;
        Quick.Progress = null;
        Later();
    }

    /// The answer over the selection it came from (or into that window when it came from the clipboard).
    public void PasteQuick()
    {
        if (Quick.Result is not { } text) return;
        Window.Dismiss();
        _ = Clipboard.PasteText(text, Quick.Target, Quick.Secret);
    }

    /// The text and the answer go on in an AI chat.
    public void QuickToChat()
    {
        string intro = Quick.Result is { } r && Quick.Source.Length == 0
            ? Tr($"‘{Quick.ActionTitle}’ 실행 결과입니다. 이어서 이야기해 볼까요?\n\n[결과]\n{r}", $"Here is the result of ‘{Quick.ActionTitle}’. Let's continue from here.\n\n[Result]\n{r}")
            : Quick.Result is { } r2
            ? Tr($"아래 글에 ‘{Quick.ActionTitle}’ 작업을 실행한 결과입니다. 이어서 이야기해 볼까요?\n\n[원문]\n{Quick.Source}\n\n[결과]\n{r2}", $"Ran ‘{Quick.ActionTitle}’ on the text below and got this result. Let's continue from here.\n\n[Original]\n{Quick.Source}\n\n[Result]\n{r2}")
            : Quick.Source;
        Window.ShowChat(Chats.New(), intro);
    }

    [DllImport("user32.dll")] private static extern uint GetClipboardSequenceNumber();
}
