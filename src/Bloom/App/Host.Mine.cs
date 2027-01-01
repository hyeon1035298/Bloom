using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Core;
using Bloom.Native;
using Bloom.Search;

namespace Bloom.App;

/// Running 내 명령 — a script hidden (its result as a notice card) or in a console window, a snippet pasted into the
/// window in front, a chain's lines one after another — and the file actions of a search result (rename, move, copy,
/// recycle) the way Explorer does them.
internal sealed partial class Host
{
    private readonly Dictionary<string, Action> runningScripts = new();
    private readonly Dictionary<string, string> lastOutput = new();

    public bool IsRunning(UserCommand c) => runningScripts.ContainsKey(c.Id);

    public string? LastOutput(UserCommand c) => lastOutput.GetValueOrDefault(c.Id);

    /// `secret`: a copy that stays out of clipboard histories (ClipboardHistory.TextNow).
    internal string ClipText(out bool secret, bool allowPrivate = true)
    {
        secret = false;
        try
        {
            return Clipboard.TextNow(out secret, allowPrivate) ?? "";
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return "";
        }
    }

    /// `template` with its placeholders filled, and whether the text stays out of clipboard histories: {clipboard} put in
    /// a copy that does, or {input} an input that does (`secretInput`: a chain's line filled from such a copy).
    internal (string text, bool secret) Fill(string template, string input, bool secretInput)
    {
        bool secret = secretInput && template.Contains("{input}", StringComparison.OrdinalIgnoreCase);
        string ClipboardValue()
        {
            string copied = ClipText(out bool marked);
            secret |= marked;
            return copied;
        }
        string text = UserCommands.Expand(template, input, ClipboardValue);
        return (text, secret);
    }

    /// Capture the clipboard, its privacy mark and the time on the caller. Only the worker resolves program paths.
    internal (Func<string> Expand, bool Secret) ScriptInput(string template, string input, bool secretInput)
    {
        var now = DateTime.Now;
        bool secret = secretInput && template.Contains("{input}", StringComparison.OrdinalIgnoreCase);
        string copied = "";
        if (template.Contains("{clipboard}", StringComparison.OrdinalIgnoreCase))
        {
            copied = ClipText(out bool marked);
            secret |= marked;
        }
        return (() => UserCommands.ScriptLine(template, input, () => copied, now), secret);
    }

    /// A snippet's text on the clipboard, not pasted.
    public void CopySnippet(UserCommand c, string input) => _ = PutSnippet(c.Body, input, false, paste: false);

    private async Task PutSnippet(string body, string input, bool secretInput, bool paste)
    {
        bool secret = secretInput && body.Contains("{input}", StringComparison.OrdinalIgnoreCase);
        // Reading the selection may change the clipboard. Keep the original copy for {clipboard} only.
        string copied = "";
        if (body.Contains("{clipboard}", StringComparison.OrdinalIgnoreCase))
        {
            copied = ClipText(out bool marked);
            secret |= marked;
        }
        IntPtr target = Clipboard.LastForeground;
        string selected = "";
        if (body.Contains("{selection}", StringComparison.OrdinalIgnoreCase))
        {
            if (target == IntPtr.Zero) return;
            var taken = await CopySelection(target, default);
            if (taken.text is null || Quitting || Win32.GetForegroundWindow() != target) return;
            selected = taken.text;
            secret |= taken.secret;
        }
        var line = UserCommands.Snippet(body, input, () => copied, selected);
        if (line.Text.Length == 0) return;
        if (paste) await Clipboard.PasteText(line.Text, target, secret, line.Left);
        else Launch.Copy(line.Text, secret);
    }

    public void RunMine(UserCommand c, string input, bool? show = null, bool admin = false) =>
        _ = RunMineAsync(c, input, show, admin);

    /// A chain waits until launch, not until the command exits.
    /// `show` / `admin`: this once in a console window (as administrator); `depth`: how deep in chains this run is;
    /// `secretInput`: `input` stays out of clipboard histories (Fill).
    internal async Task RunMineAsync(UserCommand c, string input, bool? show = null, bool admin = false, int depth = 0, bool secretInput = false)
    {
        switch (c.Kind)
        {
            case "snippet":
                _ = PutSnippet(c.Body, input, secretInput, paste: true);
                break;
            case "chain":
                _ = RunChain(c, input, depth, secretInput);
                break;
            case "ai":
                StartAiCommand(c);
                break;
            default:
                try
                {
                    await RunScript(c, input, show ?? c.ShowWindow, admin, secretInput);
                }
                catch (CommandValueException e) when (depth == 0)
                {
                    // a value this template can't hand to a program safely: said here for every first-level way in (rows,
                    // the AI's run_command); a chain's step lets it through, and the chain lists the step as skipped
                    Notices.Result(false, Head(false), c.Name, e.Message, keep: true);
                }
                break;
        }
    }

    public void StopMine(UserCommand c) => runningScripts.GetValueOrDefault(c.Id)?.Invoke();

    private static void StopScript(Process p)
    {
        try
        {
            p.Kill(true);
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or AggregateException)
        {
            /* already gone or a child could not be ended */
        }
    }

    private static string Head(bool ok) => ok ? Tr("사용자 명령 완료", "Custom command completed") : Tr("사용자 명령 실패", "Custom command failed");

    internal static Task<Process?> StartScript(Func<string> expand, bool show, bool admin,
        Func<ProcessStartInfo, Process?> spawn, CancellationToken stop) => Task.Run(() =>
    {
        string line = expand();
        stop.ThrowIfCancellationRequested();
        var psi = UserCommands.StartInfo(line, show || admin);
        if (admin) psi.Verb = "runas";
        return psi.UseShellExecute ? Launch() : Bloom.Ai.ChildProcess.Launching(Launch);

        Process? Launch()
        {
            // Stop can arrive while another child still owns the launch gate.
            stop.ThrowIfCancellationRequested();
            return spawn(psi);
        }
    }, stop);

    private async Task RunScript(UserCommand c, string input, bool show, bool admin, bool secretInput)
    {
        bool hidden = !show && !admin;
        if (hidden && runningScripts.ContainsKey(c.Id))
        {
            Window.ShowToast(Tr($"‘{c.Name}’ 실행 중", $"Running ‘{c.Name}’"));
            return;
        }
        var (expand, secret) = ScriptInput(c.Body, input, secretInput);
        // A failure notice can be opened again. A private argument must not become its title.
        string? actionInput = secretInput ? null : input;
        void OpenActions()
        {
            OpenView(Mode.Commands, c.Name);
            Window.OpenActions(Engine.FromCommand(c, actionInput));
        }
        using var waiting = new CancellationTokenSource();
        if (hidden)
        {
            runningScripts.Add(c.Id, waiting.Cancel);
            Later();
        }
        Process? p = null;
        try
        {
            p = await StartScript(expand, show, admin, psi => Quitting ? null : Bloom.Ai.ChildProcess.Spawn(psi), waiting.Token);
        }
        catch (OperationCanceledException) when (waiting.IsCancellationRequested) { return; }
        catch (CommandValueException) { throw; } // the chain lists a refused step; a direct run says why
        catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223)
        {
            return; // the administrator question was answered no
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            if (Quitting || waiting.IsCancellationRequested) return;
            if (secret) Log.Write($"my command: {e.GetType().Name}");
            else Log.Error("my command " + c.Name, e);
            Notices.Result(false, Head(false), c.Name, Tr("명령을 실행하지 못했습니다. 파일 경로와 권한을 확인하고 다시 실행하세요.", "Could not run the command. Check the file path and permissions, then try again."), Tr("명령 동작 열기", "Open Command Actions"), OpenActions, keep: true);
            return;
        }
        finally
        {
            if (hidden && p is null)
            {
                runningScripts.Remove(c.Id);
                if (!Quitting) Later();
            }
        }
        if (p is null) return;
        if (!hidden)
        {
            p.Dispose(); // the terminal runs on its own
            return;
        }
        runningScripts[c.Id] = () => StopScript(p);
        if (waiting.IsCancellationRequested) StopScript(p); // Stop during the launch itself
        var clock = Stopwatch.StartNew();
        _ = Task.Run(async () =>
        {
            var (code, output, error) = await ReadScript(p);
            await ui.InvokeAsync(() =>
            {
                runningScripts.Remove(c.Id);
                if (Quitting) return;
                bool ok = code == 0;
                // what the command printed last says how it went: a success shows it (or the time it took), a failure
                // its exit code and that line, with the command's actions (마지막 출력 복사, 명령 편집) one click away
                string? said = RememberOutput(c, ok, output, error, secret);
                if (ok) Notices.Result(true, Head(true), c.Name, said ?? Tr($"소요 시간 {Notices.Span(clock.Elapsed)}", $"Duration: {Notices.Span(clock.Elapsed)}"), keep: true);
                else Notices.Result(false, Head(false), c.Name, said is null ? Tr($"종료 코드 {code}", $"Exit code {code}") : Tr($"종료 코드 {code}, {said}", $"Exit code {code}, {said}"),
                    Tr("명령 동작 열기", "Open Command Actions"), OpenActions, keep: true);
                Later();
            });
        });
    }

    internal static async Task<(int Code, string Output, string Error)> ReadScript(Process process)
    {
        using (process)
        {
            try
            {
                return await CommandOutput.ReadAsync(process, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception e) when (e is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                Log.Error("command output", e);
                return (-1, "", "");
            }
        }
    }

    /// A script can echo its arguments on either stream. Keep neither a preview nor a notice line for a private run.
    internal string? RememberOutput(UserCommand c, bool ok, string output, string error, bool secret)
    {
        if (secret)
        {
            lastOutput.Remove(c.Id);
            return null;
        }
        lastOutput[c.Id] = (output.TrimEnd() + (error.Trim().Length > 0 ? "\n" + error.Trim() : "")).Trim();
        return UserCommands.LastLine(ok ? output : error.Trim().Length > 0 ? error : output);
    }

    /// A chain: each line as if typed in the search line and Enter pressed on its first answer in the default section
    /// order (Engine.StepAction); "기다리기 2초" waits.
    /// Lines that find nothing are skipped, and a notice says which.
    private async Task RunChain(UserCommand c, string input, int depth, bool secretInput)
    {
        if (depth > 2)
        {
            Notices.Result(false, Head(false), c.Name, Tr("묶음 명령은 3단계까지 포함할 수 있습니다. 단계를 줄여 주세요.", "Command groups can be nested up to 3 levels deep. Reduce the number of levels."), keep: true);
            return;
        }
        await Task.Delay(150); // the launcher is out of the way first
        var skipped = new List<string>();
        foreach (string line in UserCommands.Steps(c.Body))
        {
            var (step, secret) = Fill(line, input, secretInput);
            string said = secret ? line : step; // the log and the kept notice: never the words of a secret copy
            if (UserCommands.Wait(step) is { } wait)
            {
                await Task.Delay(wait);
                continue;
            }
            if (Engine.StepAction(step, depth, secret) is { } run)
            {
                try
                {
                    await run();
                }
                catch (Exception e) when (e is InvalidOperationException or IOException or System.ComponentModel.Win32Exception)
                {
                    if (secret) Log.Write($"chain step: {e.GetType().Name}");
                    else Log.Error("chain step " + said, e);
                    skipped.Add(said);
                }
                await Task.Delay(350); // an app or a page gets a moment to open before the next line
            }
            else skipped.Add(said);
        }
        if (skipped.Count > 0) Notices.Result(false, Head(false), c.Name, Tr($"건너뛴 단계: {string.Join(", ", skipped)}", $"Skipped steps: {string.Join(", ", skipped)}"), keep: true);
    }

    // ── file actions (Ctrl+K on a file or folder) ─────────────────────────────────────────────
    /// 다른 폴더로 옮기기 / 복사: the Windows folder picker, then Explorer's own move or copy.
    public void MoveOrCopy(string path, bool move)
    {
        Window.Dismiss();
        var pick = new Microsoft.Win32.OpenFolderDialog
        {
            Title = move ? Tr("이동할 폴더 선택", "Select Destination Folder to Move") : Tr("복사할 폴더 선택", "Select Destination Folder to Copy"),
            InitialDirectory = Path.GetDirectoryName(path.TrimEnd('\\')) ?? "",
        };
        if (pick.ShowDialog() != true) return;
        string name = Path.GetFileName(path.TrimEnd('\\'));
        FileUndo? undo = null;
        bool ok = move ? FileUndo.Track(path, Path.Combine(pick.FolderName, name), () => ShellFiles.MoveTo(path, pick.FolderName, IntPtr.Zero), out undo)
            : ShellFiles.CopyTo(path, pick.FolderName, IntPtr.Zero);
        if (ok && move) Window.ForgetFileUndo();
        if (ok && undo is not null)
            Notices.Result(true, Tr("파일 이동 완료", "File moved"), name, pick.FolderName, Tr("되돌리기", "Undo"), Window.OfferUndo(() => Window.RestoreFile(undo)));
        else if (ok) Notices.Result(true, move ? Tr("파일 이동 완료", "File moved") : Tr("파일 복사 완료", "File copied"), name, pick.FolderName);
        else if (File.Exists(path) || Directory.Exists(path)) Notices.Result(false, Tr("파일 변경 없음", "File unchanged"), name, move ? Tr("파일을 옮기지 못했거나 취소했습니다. 대상 폴더와 권한을 확인하고 다시 시도하세요", "File move failed or was canceled. Check the destination folder and permissions, then try again") : Tr("파일을 복사하지 못했거나 취소했습니다. 대상 폴더와 권한을 확인하고 다시 시도하세요", "File copy failed or was canceled. Check the destination folder and permissions, then try again"));
    }
}
