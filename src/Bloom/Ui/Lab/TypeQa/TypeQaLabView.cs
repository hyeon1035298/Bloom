using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Bloom.Core;
using Bloom.Lab;

namespace Bloom.Ui;

/// Type QA (LabKind.TypeQa): the engine measures a glyph picture, two versions of one or a font file with its 13 fixed
/// checks; a hand-drawn glyph picture then goes through 반복 횟수 correction rounds where the session's AI moves glyphs
/// and the engine measures again (TypeQaRunner), and the round with the fewest 수정 is the result. A font-typeset
/// picture is measured only: its kerning values are in the I7 card. The composer under the result asks about the
/// report, or moves glyphs again when the AI answers with moves.
internal sealed class TypeQaLabView : LabView
{
    /// The widest the start panel and the result are drawn (direction A's centred column).
    public const double StartWidth = 1240, ResultWidth = 1400, InstallWidth = 640;

    private const double SideMargin = 26, TopMargin = 28;

    private readonly ContentControl body = new();
    private readonly TypeQaRunner runner;
    private TypeQaStartPanel? start;
    private TypeQaInstallCard? install;
    private TypeQaResultPanel? result;
    private CancellationTokenSource? cts;
    private string? status;
    private int? picked; // the round chip picked; the result round until then and after each run

    public TypeQaLabView(LabSession session, ILabHost host) : base(session, host)
    {
        runner = new TypeQaRunner(session, s =>
        {
            status = s;
            ShowResult();
        });
        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = body,
            Focusable = false,
        };
        body.Margin = new Thickness(SideMargin, TopMargin, SideMargin, TopMargin);
        Children.Add(scroll);
        if (Started) ShowResult();
        else ShowStart();
    }

    public override bool Busy => cts is not null || install?.Busy == true;

    public override Thickness StartInset => body.Margin;

    public override IReadOnlyList<FrameworkElement> BarTools
    {
        get
        {
            if (!Started || Shown() is not { } round) return [];
            string summary = Path.Combine(Path.GetDirectoryName(round.Report)!, TypeQaRun.SummaryFile);
            return [new LabGhostButton(Search.G.Page, Tr("보고서 열기", "Open report"), () => Host.Open(summary))];
        }
    }

    public override void Stop()
    {
        cts?.Cancel();
        install?.Stop();
    }

    public override bool Accept(IReadOnlyList<string> files) => !Started && start?.Accept(files) == true;

    private void ShowStart()
    {
        if (!TypeQaEngine.Installed)
        {
            install = new TypeQaInstallCard { MaxWidth = InstallWidth, VerticalAlignment = VerticalAlignment.Top };
            install.Installed += ShowStart;
            body.Content = install;
            return;
        }
        install = null;
        start = new TypeQaStartPanel(Session) { MaxWidth = StartWidth };
        start.Started += s => _ = Begin(s);
        body.Content = start;
    }

    /// The rounds on disk, the one picked (the result unless a chip was picked) and the result's index.
    private (List<TypeQaRound> rounds, int shown, int best) State()
    {
        var rounds = TypeQaSessionState.Rounds(Session);
        int best = TypeQaSessionState.Best(rounds);
        int shown = picked is { } p && p < rounds.Count ? p : best;
        return (rounds, shown, best);
    }

    private TypeQaRound? Shown()
    {
        var (rounds, shown, _) = State();
        return shown >= 0 ? rounds[shown] : null;
    }

    private void ShowResult()
    {
        if (result is null)
        {
            result = new TypeQaResultPanel(Host.Open) { MaxWidth = ResultWidth };
            result.Picked += i =>
            {
                picked = i;
                ShowResult();
                Host.Relayout(this); // the bar's 보고서 열기 follows the round shown
            };
            body.Content = result;
        }
        var (all, shown, bestIndex) = State();
        string? line = Busy ? status : Session.Status == LabStatus.Stopped ? Tr("정지됨", "Stopped") : null;
        var files = TypeQaSessionState.Files(Session);
        result.Show(all, shown, bestIndex, line, Session.Error, files.Count > 0 ? files[0] : null);
    }

    private async Task Begin(TypeQaStart s)
    {
        try
        {
            foreach (string f in s.Files) LabStore.AddInput(Session, f);
            var answers = new Dictionary<string, string>(s.Answers, StringComparer.Ordinal);
            // a file an answer names (the version without decoration) is kept with the session too
            foreach (var (id, value) in s.Answers)
                if (id != TypeQaArgs.TextId && value.Length > 0 && Path.IsPathFullyQualified(value) && File.Exists(value))
                    answers[id] = TypeQaSessionState.Full(Session, LabStore.AddInput(Session, value));
            if (TypeQaMode.Asks(s.Mode))
                await File.WriteAllTextAsync(TypeQaSessionState.TextPath(Session), s.Text.Replace("\r\n", "\n").Trim('\n') + "\n", new UTF8Encoding(false));
            TypeQaSessionState.SetAnswers(Session, s.Mode, answers);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("type-qa start", e);
            Host.Toast(Tr("입력 파일을 실험실 폴더에 넣지 못했습니다", "Could not copy the input file to the Lab folder"));
            return;
        }
        Session.Rounds = s.Rounds;
        if (Session.Title.Length == 0) Session.Title = Path.GetFileNameWithoutExtension(s.Files[0]);
        Session.Status = LabStatus.Running;
        Host.Saved(Session);
        start = null;
        ShowResult();
        Host.Relayout(this);
        await Work(ct => runner.Run(ct));
    }

    /// Runs `step` as the session's work: the status line while it runs, the session saved as done, failed or stopped.
    private async Task Work(Func<CancellationToken, Task<string?>> step)
    {
        cts = new CancellationTokenSource();
        picked = null;
        Session.Status = LabStatus.Running;
        Session.Error = null;
        string? stop;
        try
        {
            stop = await step(cts.Token);
            Session.Status = TypeQaSessionState.Rounds(Session).Count > 0 ? LabStatus.Done : LabStatus.Failed;
        }
        catch (OperationCanceledException)
        {
            stop = null;
            Session.Status = LabStatus.Stopped;
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            Log.Error("type-qa run", e);
            stop = Tr("Type QA를 마치지 못했습니다. ", "Type QA did not finish. ") + e.Message;
            Session.Status = TypeQaSessionState.Rounds(Session).Count > 0 ? LabStatus.Done : LabStatus.Failed;
        }
        finally
        {
            cts.Dispose();
            cts = null;
            status = null;
        }
        var chat = LabChat.Of(Session);
        chat.EndOpen(stop is null ? LabStatus.Stopped : LabStatus.Failed, stop);
        chat.Reply(stop, failed: true); // not twice where a step failed with it
        Session.Error = stop;
        Host.Saved(Session);
        ShowResult();
        Host.Relayout(this);
    }

    public override async Task<string?> FollowUp(string text, IReadOnlyList<string> files, CancellationToken ct)
    {
        if (Busy || TypeQaSessionState.Rounds(Session) is not { Count: > 0 } rounds) return null;
        var chosen = rounds[TypeQaSessionState.Best(rounds)];
        TypeQaPieces? pieces;
        string? answer, error;
        try
        {
            pieces = await runner.Pieces(chosen, ct);
            (answer, error) = await runner.Ask(chosen, pieces, text, files, ct);
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Log.Error("type-qa follow-up", e);
            return Tr("보고서를 읽지 못했습니다", "Could not read the report");
        }
        ct.ThrowIfCancellationRequested();
        if (error is not null) return error;
        var moves = pieces is null ? [] : TypeQaMoves.Parse(answer, pieces.Pieces);
        if (moves.Count == 0) return answer;
        // the AI answered with moves: one more round from the result, measured like the others
        int n = rounds.Max(r => r.Number) + 1;
        using var link = ct.Register(Stop);
        await Work(c => runner.Round(n, moves, c));
        ct.ThrowIfCancellationRequested();
        var after = TypeQaSessionState.Rounds(Session).FirstOrDefault(r => r.Number == n);
        return after is null
            ? Session.Error
            : Tr($"보정 {n}에서 글자 {moves.Count}개를 옮겨 다시 쟀습니다. 수정 {after.Parsed.Fixes}", $"Correction {n} moved {moves.Count} glyphs and measured again. Fixes {after.Parsed.Fixes}");
    }
}
