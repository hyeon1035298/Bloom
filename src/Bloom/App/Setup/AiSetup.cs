using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Bloom.Core;

namespace Bloom.App;

/// Shared by first run, Settings and the empty AI block. Call on the UI thread. DetectAsync only looks at files.
/// An explicit action checks or installs one tool; a separate sign-in click lets the CLI open its own window.
internal sealed class AiSetup
{
    private enum Request { Detect, Check, Install, SignIn }

    private readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
    private readonly SetupRunner? runner;
    private readonly SetupTool[] rows;
    private readonly Dictionary<string, CancellationTokenSource> running = new();
    private readonly Dictionary<string, Request> last = new();
    private readonly SemaphoreSlim login = new(1);
    private bool stopped;

    public static AiSetup Shared { get; } = new(new SetupRunner());

    internal AiSetup(SetupRunner runner)
    {
        this.runner = runner;
        rows = [new("claude"), new("chatgpt"), new("omp")];
    }

    // A picture has no runner: even a click in a preview cannot install or start anything.
    internal AiSetup(SetupTool[] samples) => rows = samples;

    public event Action<SetupTool>? Changed;
    public IReadOnlyList<SetupTool> Tools => rows;
    public SetupTool this[string kind] => rows.First(t => t.Kind == kind);

    public Task DetectAsync() => Task.WhenAll(rows.Select(t => Run(t.Kind, Request.Detect)));
    public Task StartAsync(string kind) => Run(kind, this[kind].State == SetupState.Missing ? Request.Install : Request.Check);
    public Task SignInAsync(string kind, string? fromAccount = null) => Run(kind, Request.SignIn, fromAccount);
    public Task RetryAsync(string kind) => Run(kind, last.GetValueOrDefault(kind, Request.Detect));

    public void Cancel(string kind)
    {
        ui.VerifyAccess();
        if (running.TryGetValue(kind, out var source)) source.Cancel();
    }

    // Closing one screen leaves setup available to the others. Only the end of Bloom
    // cancels every transfer, pending check and wait for a sign-in.
    public void Shutdown()
    {
        ui.VerifyAccess();
        stopped = true;
        foreach (var source in running.Values.ToArray()) source.Cancel();
    }

    public Task ActAsync(string kind)
    {
        if (this[kind].Busy)
        {
            Cancel(kind);
            return Task.CompletedTask;
        }
        return this[kind].State switch
        {
            SetupState.NeedsSignIn => SignInAsync(kind),
            SetupState.Failed or SetupState.Cancelled => RetryAsync(kind),
            _ => StartAsync(kind),
        };
    }

    private void Publish(SetupTool row)
    {
        ui.VerifyAccess();
        rows[Array.FindIndex(rows, t => t.Kind == row.Kind)] = row;
        if (!stopped) Changed?.Invoke(row);
    }

    private async Task Run(string kind, Request request, string? fromAccount = null)
    {
        ui.VerifyAccess();
        if (stopped || runner is null || running.ContainsKey(kind) || ui.HasShutdownStarted) return;
        var before = this[kind];
        if (request == Request.SignIn && before.Path is null) return;
        // The default account's menu offers to add an account. It never retries a different account on the tool's row.
        if (fromAccount is not null) before = before with { AccountId = fromAccount };
        using var source = new CancellationTokenSource();
        running.Add(kind, source);
        if (request != Request.Detect) last[kind] = request;
        var ct = source.Token;
        var row = before with { State = SetupState.Looking, Error = null, Step = "", Progress = null };
        bool waiting = false;
        // Closing a setup page leaves work running for the other pages. Ending the dispatcher does not.
        void Ending(object? sender, EventArgs args) => source.Cancel();
        ui.ShutdownStarted += Ending;
        try
        {
            Publish(row);
            string? file = await Task.Run(() => runner.Locate(kind), ct);
            ct.ThrowIfCancellationRequested();
            bool same = string.Equals(file, before.Path, StringComparison.OrdinalIgnoreCase);
            if (request == Request.Detect && same && last.ContainsKey(kind))
            {
                row = before;
                if (!runner.AccountLeft(before)) return;
                row = before with { State = SetupState.Installed, AccountId = null, Error = null }; // signed out in the settings since
                last.Remove(kind);
                return;
            }
            row = row with
            {
                Path = file,
                Version = same ? before.Version : null,
                AccountId = same ? before.AccountId : null,
                State = file is null ? SetupState.Missing : SetupState.Installed,
            };
            // A different executable appeared after the row was displayed. As in a passive scan, let chat
            // find it but wait for another click before executing anything.
            if (request == Request.Detect || file is not null && !same)
            {
                if (file is null) return;
                row = row with { Version = await Task.Run(() => FileVersion(file), ct) };
                await runner.ConnectFoundAsync(kind, file, ct);
                return;
            }
            row = row with { LogPath = Path.Combine(Paths.Local, "logs", $"setup-{kind}.log") };
            SetupRunner.Write(row, $"{request} {row.Name} {row.Source}");
            if (file is null)
            {
                if (request != Request.Install) return; // Check is never consent to install
                row = row with { State = SetupState.Installing };
                Publish(row);
                var progress = new Progress<(string step, double? fraction)>(value =>
                {
                    // Progress may be queued behind completion, cancellation or even a new attempt.
                    if (running.GetValueOrDefault(kind) != source || ct.IsCancellationRequested || row.State != SetupState.Installing) return;
                    row = row with { Step = value.step, Progress = value.fraction };
                    Publish(row);
                });
                string installed = await Task.Run(() => runner.InstallAsync(kind, progress, ct), ct);
                file = await Task.Run(() => runner.Locate(kind), ct);
                if (file is null || !string.Equals(file, installed, StringComparison.OrdinalIgnoreCase)) throw new SetupError(SetupError.Missing);
            }
            ct.ThrowIfCancellationRequested();
            last[kind] = request == Request.Install ? Request.Check : request;
            row = row with { State = SetupState.Installed, Path = file, Step = Tr("도구 확인 중", "Checking the tool"), Progress = null };
            Publish(row);
            string version = await Task.Run(() => runner.VersionAsync(row, ct), ct);
            ct.ThrowIfCancellationRequested();
            await runner.ConnectAsync(kind, file, ct);
            ct.ThrowIfCancellationRequested();
            row = row with { Version = version };
            var account = runner.Account(row, signIn: false);
            row = row with { Step = CheckingSignIn };
            Publish(row);
            if (!await Task.Run(() => runner.SignedInAsync(row, account, ct), ct))
            {
                if (request != Request.SignIn || before.AccountId != account?.Id)
                {
                    // A login should affect only the account the row described before the click.
                    row = row with { State = SetupState.NeedsSignIn, AccountId = account?.Id };
                    return;
                }
                row = row with { State = SetupState.SigningIn, Step = Tr("로그인 대기 중", "Waiting to sign in") };
                Publish(row);
                await login.WaitAsync(ct);
                waiting = true;
                // A different tool may have been selected while another sign-in held the terminal. Check before
                // adding an account: the login resolves the executable again from the current settings.
                string? current = await Task.Run(() => runner.Locate(kind), ct);
                ct.ThrowIfCancellationRequested();
                if (!string.Equals(current, file, StringComparison.OrdinalIgnoreCase))
                {
                    row = row with { Path = current, Version = null, AccountId = null, State = current is null ? SetupState.Missing : SetupState.Installed };
                    return;
                }
                if (runner.Account(row, signIn: false)?.Id != row.AccountId) throw new SetupError(SetupError.Check);
                account = runner.Account(row, signIn: true);
                row = row with { Step = "", AccountId = account?.Id };
                Publish(row);
                await runner.LoginAsync(row, account, ct);
                ct.ThrowIfCancellationRequested();
                row = row with { Step = CheckingSignIn };
                Publish(row);
                if (!await Task.Run(() => runner.SignedInAsync(row, account, ct), ct)) throw new SetupError(SetupError.SignIn);
            }
            row = row with { State = SetupState.Ready, AccountId = account?.Id };
            // A sign-out while the CLI was answering could not start a second scan of this row.
            if (runner.AccountLeft(row))
            {
                row = row with { State = SetupState.Installed, AccountId = null };
                last.Remove(kind);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // The final row records cancellation, not a failed check or install.
        }
        catch (Exception e)
        {
            row = row with { State = SetupState.Failed, Error = SetupError.Explain(e) };
            SetupRunner.Write(row, e switch
            {
                System.Net.Http.HttpRequestException http => $"HTTP {(int?)http.StatusCode} {http.HttpRequestError}",
                System.ComponentModel.Win32Exception win => $"Windows {win.NativeErrorCode}",
                _ => $"{e.GetType().Name} 0x{e.HResult:X8}",
            });
        }
        finally
        {
            ui.ShutdownStarted -= Ending;
            if (waiting) login.Release();
            running.Remove(kind);
            if (ct.IsCancellationRequested) row = row with { State = SetupState.Cancelled, Error = null };
            if (request == Request.Detect && (ct.IsCancellationRequested || row.State == SetupState.Failed && before.State != SetupState.Failed))
                last.Remove(kind); // retry a failed scan, not a previous install
            // Keep the very same snapshot after a passive look. A card refers to the action it showed.
            if (row.Step.Length > 0 || row.Progress is not null) row = row with { Step = "", Progress = null };
            if (request != Request.Detect) SetupRunner.Write(row, row.Error ?? row.State.ToString());
            Publish(row);
        }
    }

    private static string CheckingSignIn => Tr("로그인 확인 중", "Checking sign-in");

    private static string? FileVersion(string file)
    {
        try
        {
            var version = FileVersionInfo.GetVersionInfo(file);
            return SetupRunner.VersionIn(version.ProductVersion) ?? SetupRunner.VersionIn(version.FileVersion);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { return null; }
    }
}
