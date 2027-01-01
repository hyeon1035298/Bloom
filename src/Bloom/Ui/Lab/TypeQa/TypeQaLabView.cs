using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using Bloom.Core;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// Type QA (LabKind.TypeQa): the engine measures a glyph picture, two versions of one or a font file with its 13 fixed
/// checks; a hand-drawn glyph picture then goes through correction rounds where the session's AI moves glyphs and the
/// engine measures again (TypeQaRunner), and the round with the fewest 수정 is the result. A font-typeset picture is
/// measured only: its kerning values are in the I7 check. On the canvas the picture and its corrections stand side by
/// side, the one chosen with its letters, gaps and what is to be put right drawn on it; the user ticks what to fix or
/// moves letters by hand and has it measured again. The ask line asks about the report, or moves glyphs when the AI
/// answers with moves.
internal sealed class TypeQaLabView : LabView
{
    /// How wide a picture is read for the letters' small pictures.
    private const int SmallWidth = 800;

    private readonly StudioStage stage = new();
    private readonly StudioProps page = new();
    private readonly TypeQaColumn column = new();
    private readonly TypeQaBoards boards;
    private readonly TypeQaPanel panel;
    private readonly TypeQaRunner runner;

    /// Each round's letters (null: it has none), small picture and what is ticked on it, by its number.
    private readonly Dictionary<int, (TypeQaPieces? Cut, BitmapSource? Small, TypeQaPlan? Plan)> letters = new();

    private TypeQaStartPage? start;
    private TypeQaInstallCard? install;
    private StudioProgress? steps;
    private CancellationTokenSource? cts, reading;

    /// The ask line's question while the AI has it: its answer may move letters of the round it was asked about, so no
    /// other correction starts until it is in.
    private CancellationTokenSource? asking;
    private System.Windows.Controls.TextBlock? now;
    private string? status;

    private List<TypeQaRound> rounds = new();
    private int shown = -1, best = -1;
    private int? picked; // the round chosen on the canvas; the result round until then and after a run

    /// The letters are drawn by hand, so they can be moved here.
    private bool drawn;

    /// What is chosen on the round shown: a letter's index, or a check's row.
    private int? letter;
    private string? check;

    public TypeQaLabView(LabSession session, ILabHost host) : base(session, host)
    {
        Children.Add(stage);
        runner = new TypeQaRunner(session, s =>
        {
            status = s;
            if (now is not null) now.Text = s;
            if (TypeQaSessionState.Rounds(Session).Count != rounds.Count) ShowResult();
        });
        boards = new TypeQaBoards(stage.Canvas);
        panel = new TypeQaPanel(page, host) { Changed = Edited, Run = MoveTicked };
        column.LetterPicked += i => Choose(i, null);
        column.CheckPicked += key => Choose(null, key);
        stage.Canvas.Picked += Picked;
        stage.Canvas.Dragged += (moved, done) =>
        {
            if (!done || Letter is not { } p || Plan is not { } plan) return;
            plan.PutFrame(p, moved.Area);
            Edited();
            boards.Frame(p, Moves);
        };
        if (Started) ShowResult();
        else ShowStart();
    }

    public override bool Busy => cts is not null || asking is not null || install?.Busy == true;

    /// A run's steps have the right column.
    private bool Measuring => steps is not null;

    public override StudioStage Stage => stage;

    public override FrameworkElement? Choices => rounds.Count > 0 ? column.View : null;

    public override FrameworkElement? Properties => install is null ? page : null;

    public override string? InputName => start?.Files is [var file, ..] ? Path.GetFileNameWithoutExtension(file) : null;

    public override string? FollowUpHint => rounds.Count > 0 ? Tr("어떻게 고칠까요", "What should be fixed?") : null;

    public override IReadOnlyList<FrameworkElement> BarTools
    {
        get
        {
            if (Round is not { } round) return [];
            string summary = Path.Combine(Path.GetDirectoryName(round.Report)!, TypeQaRun.SummaryFile);
            return [StudioLook.Button(G.Page, Tr("보고서 열기", "Open report"), () => Host.Open(summary))];
        }
    }

    public override LabChosen? Chosen
    {
        get
        {
            if (Letter is { } p)
                return new LabChosen(TypeQaRows.Name(p), $"The request is about glyph {TypeQaRows.Name(p)} (index {p.Index}, line {p.Line}), chosen on the picture: move only that glyph unless it says otherwise.", ChooseNothing);
            if (Finding is { } f)
                return new LabChosen(TypeQaCheckName.Short(f), $"The request is about check {f.Check} ({f.Title}) of the report.", ChooseNothing);
            return null;
        }
    }

    private TypeQaRound? Round => shown >= 0 && shown < rounds.Count ? rounds[shown] : null;

    private TypeQaPieces? Cut => Round is { } r && letters.TryGetValue(r.Number, out var l) ? l.Cut : null;

    private TypeQaPlan? Plan => Round is { } r && letters.TryGetValue(r.Number, out var l) ? l.Plan : null;

    private TypeQaPiece? Letter => letter is { } i ? Cut?.Pieces.FirstOrDefault(p => p.Index == i) : null;

    private TypeQaFinding? Finding => check is not null && Round is { } r ? r.Parsed.Findings.Where((_, i) => TypeQaColumn.CheckKey(i) == check).FirstOrDefault() : null;

    /// Letters can be moved and measured again now.
    private bool Moves => drawn && !Busy;

    public override void Stop()
    {
        cts?.Cancel();
        asking?.Cancel();
        reading?.Cancel();
        install?.Stop();
    }

    public override bool Accept(IReadOnlyList<string> files) => !Started && start?.Accept(files) == true;

    // ── the start ───────────────────────────────────────────────────────────────────────────────

    private void ShowStart()
    {
        if (!TypeQaEngine.Installed)
        {
            install = new TypeQaInstallCard();
            install.Installed += ShowStart;
            stage.Cover(install);
            return;
        }
        install = null;
        start = new TypeQaStartPage(Session, Host, page);
        start.Started += s => _ = Begin(s);
        start.FilesChanged += ShowInputs;
        ShowInputs();
    }

    private void ShowInputs()
    {
        if (start is null) return;
        stage.Cover(start.Cover());
        boards.ShowInputs(start.Files, start.Mode, start.Missing());
        Touch();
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
        start = null;
        stage.Cover(null);
        Session.Status = LabStatus.Running;
        Host.Relayout(this);
        await Work(ct => runner.Run(ct));
    }

    // ── the run ─────────────────────────────────────────────────────────────────────────────────

    /// Runs `step` as the session's work: its steps at the right while it runs, the session saved as done, failed or
    /// stopped. `show`: the round it makes is the one chosen afterwards, not the result.
    private async Task Work(Func<CancellationToken, Task<string?>> step, int? show = null)
    {
        reading?.Cancel();
        cts = new CancellationTokenSource();
        picked = null;
        ForgetChosen();
        Session.Status = LabStatus.Running;
        Session.Error = null;
        Host.Saved(Session);
        steps = new StudioProgress(Session);
        ShowResult();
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
            now = null;
            steps.Let();
            steps = null;
        }
        var chat = LabChat.Of(Session);
        chat.EndOpen(stop is null ? LabStatus.Stopped : LabStatus.Failed, stop);
        chat.Reply(stop, failed: true); // not twice where a step failed with it
        Session.Error = stop;
        Host.Saved(Session);
        if (show is { } made && TypeQaSessionState.Rounds(Session).FindIndex(r => r.Number == made) is >= 0 and var at) picked = at;
        ShowResult();
        Host.Relayout(this);
    }

    /// 다시 시도 where nothing was measured: the same inputs again.
    private void Again() => _ = Work(ct => runner.Run(ct));

    /// 옮기고 다시 재기: the ticked fixes go to the engine as moves from the round shown.
    private void MoveTicked()
    {
        if (Busy || Round is not { } from || Plan is not { } plan || plan.Moves() is not { Count: > 0 } moves) return;
        LabChat.Of(Session).User(string.Join(", ", plan.Fixes.Where(plan.Ticked).Select(f => $"{f.Letter} {f.Words}")), []);
        int n = rounds.Max(r => r.Number) + 1;
        _ = Work(ct => runner.Round(n, moves, ct, from.Number), n);
        Host.Relayout(this);
    }

    public override async Task<string?> FollowUp(string text, IReadOnlyList<string> files, CancellationToken ct)
    {
        if (Busy || Round is not { } chosen) return null;
        TypeQaPieces? pieces;
        string? answer, error;
        using var question = CancellationTokenSource.CreateLinkedTokenSource(ct);
        asking = question;
        MovesChanged();
        try
        {
            pieces = await runner.Pieces(chosen, question.Token);
            (answer, error) = await runner.Ask(chosen, pieces, text, files, question.Token);
            question.Token.ThrowIfCancellationRequested();
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Log.Error("type-qa follow-up", e);
            return Tr("보고서를 읽지 못했습니다", "Could not read the report");
        }
        finally
        {
            asking = null; // a correction it leads to starts below with nothing awaited between
            MovesChanged();
        }
        if (error is not null) return error;
        var moves = pieces is null ? [] : TypeQaMoves.Parse(answer, pieces.Pieces);
        if (moves.Count == 0) return answer;
        // the AI answered with moves: one more round from the one shown, measured like the others
        int n = TypeQaSessionState.Rounds(Session).Max(r => r.Number) + 1;
        using var link = ct.Register(Stop);
        await Work(c => runner.Round(n, moves, c, chosen.Number), n);
        ct.ThrowIfCancellationRequested();
        var after = TypeQaSessionState.Rounds(Session).FirstOrDefault(r => r.Number == n);
        return after is null
            ? Session.Error
            : Tr($"보정 {n}에서 글자 {moves.Count}개를 옮겨 다시 쟀습니다. 수정 {after.Parsed.Fixes}", $"Correction {n} moved {moves.Count} glyphs and measured again. Fixes {after.Parsed.Fixes}");
    }

    // ── what is shown ───────────────────────────────────────────────────────────────────────────

    /// The rounds on disk, the one chosen (the result until another is) and everything round them.
    private void ShowResult()
    {
        rounds = TypeQaSessionState.Rounds(Session);
        best = TypeQaSessionState.Best(rounds);
        shown = picked is { } p && p < rounds.Count ? p : best;
        var files = TypeQaSessionState.Files(Session);
        string mode = TypeQaSessionState.Mode(Session);
        if (Round is not { } round)
        {
            boards.ShowInputs(files, mode);
            if (Measuring) ShowRunning();
            else StudioPages.Failed(page, LabKind.TypeQa, Session.Error ?? Tr("정지됨. 다시 시도하세요.", "Stopped. Please try again."), Again);
            Touch();
            return;
        }
        boards.ShowRounds(rounds, shown, best, files, mode);
        ShowLetters();
        ShowChosen();
        if (!Measuring && !letters.ContainsKey(round.Number)) _ = ReadLetters(round);
        Touch();
    }

    /// The left column and the marks over the round shown.
    private void ShowLetters()
    {
        if (Round is not { } round) return;
        letters.TryGetValue(round.Number, out var l);
        column.Show(round.Parsed, l.Cut, l.Plan, l.Small, letter, check);
        boards.Mark(l.Cut, l.Cut is null ? [] : TypeQaRows.Gaps(round.Parsed, l.Cut.Pieces), l.Plan, () => letter);
    }

    /// The letters of a round, cut and read in the background the first time it shows.
    private async Task ReadLetters(TypeQaRound round)
    {
        reading?.Cancel();
        using var source = new CancellationTokenSource();
        reading = source;
        try
        {
            var cut = await runner.Letters(round, source.Token);
            drawn = TypeQaEngine.Installed && await runner.Corrects(source.Token);
            var small = cut is null ? null : await Task.Run(() => PictureFiles.Load(round.Picture, SmallWidth), source.Token);
            letters[round.Number] = (cut, small, cut is null ? null : new TypeQaPlan(cut.Pieces, TypeQaRows.Fixes(round.Parsed, cut.Pieces, cut.Lines)));
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (InvalidOperationException e)
        {
            Log.Error("type-qa letters", e);
            letters[round.Number] = default;
        }
        finally
        {
            if (ReferenceEquals(reading, source)) reading = null;
        }
        if (Round?.Number != round.Number) return;
        ShowLetters();
        ShowChosen();
        Touch();
    }

    private void ShowRunning()
    {
        if (steps is null) return;
        now = StudioProps.Words(status ?? "", faint: true);
        now.Margin = new Thickness(2, 0, 2, 10);
        StudioPages.Running(page, steps, Stop, now);
    }

    /// The right column over what is chosen, and its frame on the canvas.
    private void ShowChosen()
    {
        if (Round is not { } round) return;
        if (Letter is { } p) boards.Frame(p, Moves);
        else if (Finding is not null) FrameFinding();
        else boards.Frame(null, false);
        if (Measuring)
        {
            ShowRunning();
            return;
        }
        if (Letter is { } l && Plan is { } plan)
        {
            var line = Cut!.Pieces.Where(x => x.Line == l.Line).OrderBy(x => x.Index).ToList();
            panel.ShowLetter(l, line.IndexOf(l) + 1, TypeQaRows.Gaps(round.Parsed, Cut.Pieces).FirstOrDefault(g => g.Right == l.Index), plan, Moves);
        }
        else if (Finding is { } f) TypeQaCheckPage.Show(page, Host, f);
        else if (check is not null && round.Parsed.Skipped.Where((_, i) => TypeQaColumn.SkippedKey(i) == check).ToList() is [var (id, title, reason)]) TypeQaCheckPage.ShowSkipped(page, id, title, reason);
        else panel.ShowAll(round, NameOf(round), PictureFiles.Size(round.Picture) is ( > 0, > 0) and var (w, h) ? $"{w} × {h}" : "", Plan, Moves, Session.Status == LabStatus.Stopped ? Tr("정지됨", "Stopped") : Session.Error);
    }

    /// Moves turned on or off: the letter's frame, fields and ticks follow. A check's page has none of them, and showing
    /// it again would bring its picture back into view.
    private void MovesChanged()
    {
        if (check is null) ShowChosen();
    }

    /// What a round measured: the picture or its nth correction, both versions, or the font.
    private string NameOf(TypeQaRound round) => TypeQaSessionState.Mode(Session) switch
    {
        TypeQaMode.Compare => Tr("두 버전", "Two versions"),
        TypeQaMode.Font => Path.GetFileName(round.Picture),
        _ => TypeQaRounds.Label(round.Number),
    };

    private void FrameFinding()
    {
        for (int i = 0; i < Round!.Parsed.Findings.Count; i++)
            if (TypeQaColumn.CheckKey(i) == check) boards.Frame(i);
    }

    // ── choosing and moving ─────────────────────────────────────────────────────────────────────

    private void Picked(StudioBoard? board, string? key)
    {
        if (rounds.Count == 0) return;
        if (board is null) ChooseNothing();
        else if (key is not null && int.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out int index)) Choose(index, null);
        else if (boards.FindingOf(board) is { } finding) Choose(null, TypeQaColumn.CheckKey(finding));
        else if (boards.RoundOf(board) is { } round && round != shown)
        {
            picked = round;
            ForgetChosen();
            ShowResult();
        }
        else ChooseNothing();
    }

    private void ChooseNothing() => Choose(null, null);

    private void ForgetChosen()
    {
        letter = null;
        check = null;
    }

    private void Choose(int? nextLetter, string? nextCheck)
    {
        (letter, check) = (nextLetter, nextCheck);
        column.Choose(letter, check);
        ShowChosen();
        Touch();
    }

    internal void FormForQa()
    {
        install = null;
        start = new TypeQaStartPage(Session, Host, page, new TypeQaQuestions(TypeQaMode.Glyphs, "", "", [], [], [""], ""));
        ShowInputs();
    }

    internal void SkipForQa() => Choose(null, TypeQaColumn.SkippedKey(0));

    internal override bool ChooseForQa()
    {
        if (Round is null) return false;
        if (Plan is not { Fixes.Count: > 0 } plan)
        {
            Choose(null, TypeQaColumn.CheckKey(0));
            return true;
        }
        plan.Tick(plan.Fixes[0], true);
        Choose(plan.Fixes[0].Index, null);
        Edited();
        return true;
    }

    /// 옮기고 다시 재기 over what ChooseForQa ticked; the engine runs, no AI does.
    internal void MoveForQa() => MoveTicked();

    /// Something was ticked, typed or moved: the letters' ends, the marks and the right column's amounts follow; the
    /// fields stay where they are.
    private void Edited()
    {
        if (Plan is not { } plan) return;
        ShowLetters();
        panel.Refresh(plan, Moves);
    }
}
