using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Core;

namespace Bloom.Lab;

/// One Extract Taste session's work: measure the source, have the AI write the canvas, run the gate on it and have the AI
/// fix what it found (up to the session's 반복 횟수 rounds), then draw the canvas for the result. Also the changes asked for
/// afterwards. It keeps the session's status, options and results and says where it stands through `report` (stage line);
/// `save` stores the session (the host's Saved). Each stage is a step of 작업 기록 (the AI's live), a fix round past the
/// first under its 회차 mark. Everything runs on the UI thread between awaits.
internal sealed class TasteRunner
{
    private const int PreviewWidth = 1440, PreviewHeight = 900;
    private const double PreviewScale = 1;
    private const string CanvasScript = "canvas.js";

    private readonly LabSession session;
    private readonly Action<TasteProgress> report;
    private readonly Action save;
    private readonly LabChat chat;
    private TasteProgress progress = TasteProgress.Start;
    private LabSession? draft;

    internal Func<string, string, IReadOnlyList<string>, LabAiChoice, CancellationToken, LabStep?, Task<(string? text, string? error)>> Answer { get; init; } = LabAi.Ask;
    internal Func<string, string, CancellationToken, Task<TasteCheck>> CheckPage { get; init; } = HeadlessBrowser.Check;
    internal Func<string, string, CancellationToken, Task> DrawPage { get; init; } =
        (html, png, ct) => HeadlessBrowser.RenderHtml(html, PreviewWidth, PreviewHeight, PreviewScale, png, ct);

    public TasteRunner(LabSession session, Action<TasteProgress> report, Action save)
    {
        this.session = session;
        this.report = report;
        this.save = save;
        chat = LabChat.Of(session);
        Summary = TasteSummary.Saved(session);
    }

    /// What the cards show; updated as the canvas is written.
    public TasteSummary Summary { get; private set; }

    /// A second run can still fail while fixing a checked canvas. Show its pieces as they come, but keep them
    /// separate from the saved result (also read by the board) until the last check and preview have ended.
    public LabSession Output => draft ?? session;

    public bool HasResult => session.Results.Count > 0 || File.Exists(TasteFiles.Canvas(session))
        || File.Exists(TasteFiles.Summary(session)) || File.Exists(TasteFiles.Preview(session));

    /// The whole run from `input` (an address, or the picture or video file).
    public async Task Run(TasteSource source, string input, CancellationToken ct)
    {
        if (session.Status == LabStatus.Running) return;
        var previous = Summary;
        if (HasResult) StartDraft();
        session.Status = LabStatus.Running;
        session.Error = null;
        session.Options[TasteSources.OptionKey] = source.Key();
        if (source == TasteSource.Url) session.Options[TasteSources.AddressKey] = input;
        progress = TasteProgress.Start;
        save();
        Report();
        chat.NewRun();
        try
        {
            var evidence = await Measure(source, input, ct);
            await Write(source, evidence, ct);
            await Verify(ct);
            await Preview(ct);
            ct.ThrowIfCancellationRequested();
            if (draft is not null) Publish(draft);
            session.Status = LabStatus.Done;
        }
        catch (OperationCanceledException)
        {
            progress = progress.Fail();
            session.Status = LabStatus.Stopped;
        }
        catch (Exception e)
        {
            Log.Error("taste run", e);
            progress = progress.Fail();
            session.Status = LabStatus.Failed;
            session.Error = Why(e);
            chat.EndOpen(LabStatus.Failed, session.Error);
            chat.Reply(session.Error, failed: true); // not twice where a step failed with it
        }
        finally
        {
            FinishDraft(previous, kept: draft is not null && session.Status != LabStatus.Done);
        }
    }

    /// The user's change to the finished canvas: the AI's short reply (null when it has nothing to add). A call that
    /// fails is answered in the reply and leaves the result as it was; a stop throws OperationCanceledException.
    public async Task<string?> Change(string request, IReadOnlyList<string> files, CancellationToken ct)
    {
        if (session.Status == LabStatus.Running) return null;
        string canvas = TasteFiles.Canvas(session);
        if (!File.Exists(canvas)) return Tr("Extract Taste를 먼저 끝내세요.", "Finish Extract Taste first.");
        var previous = Summary;
        bool published = false;
        session.Status = LabStatus.Running;
        progress = TasteProgress.Revising.Begin(TasteStage.Write);
        Report();
        try
        {
            var reply = await Ask(TasteRequest.Change(request, await File.ReadAllTextAsync(canvas, ct)), files, Tr("바꾸기", "Change"), ct);
            if (reply.Html is null) return reply.Note.Length > 0 ? reply.Note : Tr("AI가 파일을 돌려주지 않았습니다.", "The AI did not return a file.");
            StartDraft();
            Install(reply);
            progress = progress.Finish();
            await Verify(ct);
            await Preview(ct);
            ct.ThrowIfCancellationRequested();
            Publish(Output);
            published = true;
            return reply.Note.Length > 0 ? reply.Note : null;
        }
        catch (Exception e) when (e is TasteException or BrowserException)
        {
            chat.EndOpen(LabStatus.Failed, e.Message);
            return e.Message;
        }
        finally
        {
            progress = TasteProgress.Complete(progress.FixRound, progress.Problems); // the canvas stands whatever the change did
            session.Status = LabStatus.Done;
            FinishDraft(previous, kept: !published);
        }
    }

    /// A colour given another hex by hand: written over in the canvas and the summary, and the pieces drawn again. No AI
    /// is asked. → what went wrong (the canvas is as it was then), or null.
    public async Task<string?> Recolour(TasteColor colour, string hex, CancellationToken ct)
    {
        var summary = Summary;
        string? before = null, shots = null; // the canvas as it was and this check's folder, once the canvas is written over
        try
        {
            string canvas = await File.ReadAllTextAsync(TasteFiles.Canvas(session), ct);
            hex = hex.ToLowerInvariant();
            var (html, count) = TasteRecolour.Replace(canvas, colour.Hex, hex);
            if (count == 0) return Tr("파일에 이 색이 HEX로 적혀 있지 않습니다. AI에게 바꿔 달라고 하세요.", "The file does not have this color as a hex. Ask the AI to change it.");
            var next = TasteSummary.Parse(TasteRecolour.Replace(JsonSerializer.Serialize(summary, Json.Options), colour.Hex, hex).Text) ?? summary;
            shots = NextShots(session);
            before = canvas;
            chat.User($"{colour.Role} {colour.Hex.ToUpperInvariant()} → {hex.ToUpperInvariant()}", []);
            session.Status = LabStatus.Running;
            progress = TasteProgress.Revising.Begin(TasteStage.Check);
            Keep(html, next);
            Report();
            progress = progress.Checked((await CheckOnce(shots, ct)).Problems.Count);
            await Preview(ct);
            return null;
        }
        catch (OperationCanceledException)
        {
            if (before is not null) PutBack(before, summary, shots!);
            return null;
        }
        catch (Exception e)
        {
            Log.Error("taste recolour", e);
            if (before is not null) PutBack(before, summary, shots!);
            string why = Why(e);
            chat.EndOpen(LabStatus.Failed, why);
            return why;
        }
        finally
        {
            if (before is not null)
            {
                progress = TasteProgress.Complete(progress.FixRound, progress.Problems);
                session.Status = LabStatus.Done;
                Finish();
            }
        }
    }

    /// The canvas as it was before a recolour that did not end, and the shots of the other one passed over from here on.
    /// Each goes as far as its files can be written: the recolour is over either way.
    private void PutBack(string html, TasteSummary summary, string shots)
    {
        Try(() => Keep(html, summary));
        if (Directory.Exists(shots)) Try(() => MarkUnfinished(shots));
    }

    /// What a failure says: the AI's or the browser's own words, else that something went wrong.
    private static string Why(Exception e) =>
        e is TasteException or BrowserException ? e.Message : Tr("Extract Taste 중 문제가 생겼습니다. 다시 시도하세요.", "Something went wrong during Extract Taste. Please try again.");

    private async Task<TasteEvidence> Measure(TasteSource source, string input, CancellationToken ct)
    {
        Step(TasteStage.Measure);
        var step = chat.Begin(TasteStage.Measure.Name());
        if (source != TasteSource.Url) input = Intake(input);
        if (draft is null) session.Title = Title(source, input);
        var evidence = await TasteMeasure.Run(source, input, TasteFiles.Round(session, 0), ct);
        step.End(LabStatus.Done);
        progress = progress.Finish();
        Report();
        return evidence;
    }

    private async Task Write(TasteSource source, TasteEvidence evidence, CancellationToken ct)
    {
        Step(TasteStage.Write);
        string template = await File.ReadAllTextAsync(TasteFiles.Template(TasteFiles.IndexName), ct);
        var reply = await Ask(TasteRequest.First(source, evidence.Label, evidence.Notes, evidence.Digest, template), evidence.Images, TasteStage.Write.Name(), ct);
        if (reply.Html is null) throw new TasteException(Tr("AI가 캔버스 파일을 돌려주지 않았습니다. 다시 시도하세요.", "The AI did not return the canvas file. Please try again."));
        Install(reply, first: true);
        progress = progress.Finish();
        Report();
    }

    /// The gate, then the fix rounds the session allows: each asks the AI for a corrected file and checks it again.
    private async Task Verify(CancellationToken ct)
    {
        Step(TasteStage.Check);
        var check = await CheckOnce(NextShots(Output), ct);
        progress = progress.Checked(check.Problems.Count).Finish();
        Step(TasteStage.Fix);
        int round = 0;
        while (!check.Passed && round < session.Rounds)
        {
            progress = progress.Fixing(++round);
            Report();
            if (session.Rounds > 1) chat.Round(round);
            var reply = await Ask(TasteRequest.Fix(check.Problems, check.Warnings, await File.ReadAllTextAsync(TasteFiles.Canvas(Output), ct)), [], TasteStage.Fix.Name(), ct);
            if (reply.Html is null) throw new TasteException(Tr("AI가 고친 파일을 돌려주지 않았습니다.", "The AI did not return a fixed file."));
            Install(reply);
            check = await CheckOnce(NextShots(Output), ct);
            progress = progress.Checked(check.Problems.Count);
        }
        progress = progress.Finish();
        Report();
    }

    /// The gate once, a step of 작업 기록 that ends with what it found. The pieces' pictures go to `shots` one by one and
    /// count only once all are there: stopped before that, the last whole check's stay the ones shown.
    private async Task<TasteCheck> CheckOnce(string shots, CancellationToken ct)
    {
        var step = chat.Begin(TasteStage.Check.Name());
        string mark = MarkUnfinished(shots);
        var check = await CheckPage(TasteFiles.Canvas(Output), shots, ct);
        ct.ThrowIfCancellationRequested();
        File.Delete(mark);
        int found = check.Problems.Count;
        step.End(LabStatus.Done, note: check.Passed ? Tr("통과", "Passed") : Tr($"고칠 곳 {found}개", $"{found} to fix"));
        return check;
    }

    /// Marks a check folder (made if need be) as unfinished → the mark's file.
    private static string MarkUnfinished(string shots)
    {
        Directory.CreateDirectory(shots);
        string mark = Path.Combine(shots, TasteFiles.UnfinishedMark);
        File.WriteAllText(mark, "");
        return mark;
    }

    /// The canvas drawn once, for the result, over the picture there is (a stop leaves that one); a page that will not
    /// draw leaves the result without a picture.
    private async Task Preview(CancellationToken ct)
    {
        string png = TasteFiles.Preview(Output);
        try
        {
            await DrawPage(TasteFiles.Canvas(Output), png, ct);
        }
        catch (BrowserException e)
        {
            Log.Error("taste preview", e);
            TryDelete(png);
        }
    }

    /// The AI asked as the step `name` of 작업 기록.
    private async Task<TasteReply> Ask(string text, IReadOnlyList<string> images, string name, CancellationToken ct)
    {
        var (answer, error) = await Answer(LabPrompts.Get("taste"), text, images, session.Ai, ct, chat.Begin(name, session.Ai));
        ct.ThrowIfCancellationRequested();
        if (error is not null) throw new TasteException(error);
        if (answer is null) throw new OperationCanceledException(ct); // (null, null): the call was stopped
        return TasteReply.Parse(answer);
    }

    /// Writes the AI's file (and its summary) as the session's canvas, with the template's canvas.js beside it.
    private void Install(TasteReply reply, bool first = false)
    {
        var parsed = TasteSummary.Parse(reply.Json);
        Keep(reply.Html!, parsed is { IsEmpty: false } ? parsed : first || Summary.IsEmpty ? TasteSummary.FromCanvas(reply.Html!) : Summary);
    }

    private void Keep(string html, TasteSummary summary)
    {
        string canvas = TasteFiles.Canvas(Output), folder = Path.GetDirectoryName(canvas)!;
        Directory.CreateDirectory(folder);
        AtomicFile.WriteText(canvas, html, durable: false);
        File.Copy(TasteFiles.Template(CanvasScript), Path.Combine(folder, CanvasScript), overwrite: true);
        Summary = summary;
        AtomicFile.WriteText(TasteFiles.Summary(Output), JsonSerializer.Serialize(Summary, Json.Options), durable: false);
    }

    private void StartDraft() => draft = new LabSession { Folder = Path.Combine(session.Folder, Path.GetRandomFileName()) };

    private void FinishDraft(TasteSummary previous, bool kept)
    {
        if (kept) Summary = previous;
        if (draft is { } work) Try(() =>
        {
            // If a rollback itself met a lock, its backups must survive the failed run.
            if (!kept || !Directory.Exists(work.Folder) || !Directory.EnumerateFiles(work.Folder, "*.old").Any())
                DataWipe.Delete(work.Folder);
        });
        draft = null;
        Finish(kept);
    }

    /// The new shots are invisible until the canvas is in place. Each file changes by rename, the canvas last;
    /// a locked destination puts the other files back and leaves the earlier shots live.
    private void Publish(LabSession ready)
    {
        string[] earlier = RoundFolders(session).Select(d => Path.Combine(d, TasteFiles.CheckDir)).Where(Directory.Exists).ToArray();
        var added = new List<string>();
        var changed = new Stack<(string File, string? Backup)>();
        void Replace(string from, string to)
        {
            string? backup = File.Exists(to) ? Path.Combine(ready.Folder, Path.GetFileName(to) + ".old") : null;
            if (backup is null) File.Move(from, to);
            else File.Replace(from, to, backup);
            changed.Push((to, backup));
        }
        string folder = Path.Combine(session.Folder, LabStore.OutputsDir);
        Directory.CreateDirectory(folder);
        try
        {
            foreach (string round in RoundFolders(ready).Order(StringComparer.Ordinal))
            {
                string shots = Path.Combine(round, TasteFiles.CheckDir);
                if (!Directory.Exists(shots)) continue;
                MarkUnfinished(shots);
                string next = NextShots(session);
                Directory.CreateDirectory(Path.GetDirectoryName(next)!);
                Directory.Move(shots, next);
                added.Add(next);
            }
            Replace(Path.Combine(ready.Folder, LabStore.OutputsDir, CanvasScript), Path.Combine(folder, CanvasScript));
            Replace(TasteFiles.Summary(ready), TasteFiles.Summary(session));
            string preview = TasteFiles.Preview(session);
            if (File.Exists(TasteFiles.Preview(ready))) Replace(TasteFiles.Preview(ready), preview);
            else if (File.Exists(preview))
            {
                string backup = Path.Combine(ready.Folder, TasteFiles.PreviewName + ".old");
                File.Move(preview, backup);
                changed.Push((preview, backup));
            }
            Replace(TasteFiles.Canvas(ready), TasteFiles.Canvas(session));
        }
        catch
        {
            while (changed.TryPop(out var old))
                if (old.Backup is null) TryDelete(old.File);
                else Try(() => File.Move(old.Backup, old.File, overwrite: true));
            foreach (string shots in added) DataWipe.Delete(shots);
            throw;
        }
        foreach (string shots in added) TryDelete(Path.Combine(shots, TasteFiles.UnfinishedMark));
        foreach (string shots in earlier) Try(() => MarkUnfinished(shots));
    }

    /// The picture or video the user chose, kept in the session's in\ (a file already there is used as it is).
    private string Intake(string file)
    {
        string inputs = Path.GetFullPath(Path.Combine(session.Folder, LabStore.InputsDir)) + Path.DirectorySeparatorChar;
        if (Path.GetFullPath(file).StartsWith(inputs, StringComparison.OrdinalIgnoreCase)) return file;
        return Path.Combine(session.Folder, LabStore.AddInput(session, file));
    }

    private static string Title(TasteSource source, string input) =>
        source == TasteSource.Url ? TasteMedia.Host(input) : Path.GetFileNameWithoutExtension(input);

    /// The check folder of the next round (rounds\r00 is the measuring's).
    private static string NextShots(LabSession target)
    {
        int last = RoundFolders(target).Select(d => int.TryParse(Path.GetFileName(d)[1..], out int n) ? n : 0).DefaultIfEmpty(0).Max();
        return Path.Combine(TasteFiles.Round(target, last + 1), TasteFiles.CheckDir);
    }

    private static string[] RoundFolders(LabSession target)
    {
        string rounds = Path.Combine(target.Folder, LabStore.RoundsDir);
        return Directory.Exists(rounds) ? Directory.GetDirectories(rounds, "r*") : [];
    }

    private void Step(TasteStage stage)
    {
        progress = progress.Begin(stage);
        progress.WriteTo(session.Options);
        save();
        Report();
    }

    private void Report() => report(progress);

    /// The run or change ended (done, failed, stopped): its results listed, the session kept.
    private void Finish(bool kept = false)
    {
        chat.EndOpen(LabStatus.Stopped); // a step left open by a stop (a failure ended it already)
        progress.WriteTo(session.Options);
        if (!kept)
        {
            session.Results.Clear();
            AddResult(TasteFiles.Canvas(session));
            AddResult(TasteFiles.Summary(session));
            AddResult(TasteFiles.Preview(session));
        }
        save();
        Report();
    }

    private void AddResult(string file)
    {
        if (File.Exists(file)) session.Results.Add(new LabResult(Path.GetFileName(file), Path.GetRelativePath(session.Folder, file), progress.FixRound, null));
    }

    private static void TryDelete(string file) => Try(() => File.Delete(file));

    /// `tidy`, which the run goes on without where a file is in use.
    private static void Try(Action tidy)
    {
        try
        {
            tidy();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("taste cleanup", e);
        }
    }
}
