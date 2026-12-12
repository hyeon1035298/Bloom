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
/// `save` stores the session (the host's Saved). Each stage is a step of 실험 채팅 (the AI's live), a fix round past the
/// first under its 회차 mark. Everything runs on the UI thread between awaits.
internal sealed class TasteRunner
{
    private const int PreviewWidth = 1440, PreviewHeight = 900;
    private const double PreviewScale = 1;
    private const string SourceKey = "source", AddressKey = "address", CanvasScript = "canvas.js";

    private readonly LabSession session;
    private readonly Action<TasteProgress> report;
    private readonly Action save;
    private readonly LabChat chat;
    private TasteProgress progress = TasteProgress.Start;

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

    /// The whole run from `input` (an address, or the picture or video file).
    public async Task Run(TasteSource source, string input, CancellationToken ct)
    {
        session.Status = LabStatus.Running;
        session.Error = null;
        session.Results.Clear();
        foreach (string old in new[] { TasteFiles.Canvas(session), TasteFiles.Summary(session), TasteFiles.Preview(session) }) TryDelete(old); // a run again starts from nothing
        Summary = TasteSummary.Empty;
        session.Options[SourceKey] = source.Key();
        if (source == TasteSource.Url) session.Options[AddressKey] = input;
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
            session.Error = e is TasteException or BrowserException ? e.Message : Tr("Extract Taste 중 문제가 생겼습니다. 다시 시도하세요.", "Something went wrong during Extract Taste. Please try again.");
            chat.EndOpen(LabStatus.Failed, session.Error);
            chat.Reply(session.Error, failed: true); // not twice where a step failed with it
        }
        finally
        {
            Finish();
        }
    }

    /// The user's change to the finished canvas: the AI's short reply (null when it has nothing to add). A call that
    /// fails is answered in the reply and leaves the result as it was; a stop throws OperationCanceledException.
    public async Task<string?> Change(string request, IReadOnlyList<string> files, CancellationToken ct)
    {
        string canvas = TasteFiles.Canvas(session);
        if (!File.Exists(canvas)) return Tr("Extract Taste를 먼저 끝내세요.", "Finish Extract Taste first.");
        session.Status = LabStatus.Running;
        progress = TasteProgress.Revising.Begin(TasteStage.Write);
        Report();
        try
        {
            var reply = await Ask(TasteRequest.Change(request, await File.ReadAllTextAsync(canvas, ct)), files, Tr("바꾸기", "Change"), ct);
            if (reply.Html is null) return reply.Note.Length > 0 ? reply.Note : Tr("AI가 파일을 돌려주지 않았습니다.", "The AI did not return a file.");
            Install(reply);
            progress = progress.Finish();
            await Verify(ct);
            await Preview(ct);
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
            Finish();
        }
    }

    private async Task<TasteEvidence> Measure(TasteSource source, string input, CancellationToken ct)
    {
        Step(TasteStage.Measure);
        var step = chat.Begin(TasteStage.Measure.Name());
        if (source != TasteSource.Url) input = Intake(input);
        session.Title = Title(source, input);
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
        Install(reply);
        progress = progress.Finish();
        Report();
    }

    /// The gate, then the fix rounds the session allows: each asks the AI for a corrected file and checks it again.
    private async Task Verify(CancellationToken ct)
    {
        Step(TasteStage.Check);
        var check = await CheckOnce(ct);
        progress = progress.Checked(check.Problems.Count).Finish();
        Step(TasteStage.Fix);
        int round = 0;
        while (!check.Passed && round < session.Rounds)
        {
            progress = progress.Fixing(++round);
            Report();
            if (session.Rounds > 1) chat.Round(round);
            var reply = await Ask(TasteRequest.Fix(check.Problems, check.Warnings, await File.ReadAllTextAsync(TasteFiles.Canvas(session), ct)), [], TasteStage.Fix.Name(), ct);
            if (reply.Html is null) throw new TasteException(Tr("AI가 고친 파일을 돌려주지 않았습니다.", "The AI did not return a fixed file."));
            Install(reply);
            check = await CheckOnce(ct);
            progress = progress.Checked(check.Problems.Count);
        }
        progress = progress.Finish();
        Report();
    }

    /// The gate once, a step of 실험 채팅 that ends with what it found.
    private async Task<TasteCheck> CheckOnce(CancellationToken ct)
    {
        var step = chat.Begin(TasteStage.Check.Name());
        var check = await HeadlessBrowser.Check(TasteFiles.Canvas(session), Path.Combine(TasteFiles.Round(session, NextRound()), TasteFiles.CheckDir), ct);
        int found = check.Problems.Count;
        step.End(LabStatus.Done, note: check.Passed ? Tr("통과", "Passed") : Tr($"고칠 곳 {found}개", $"{found} to fix"));
        return check;
    }

    /// The canvas drawn once, for the result; a page that will not draw leaves the result without a picture.
    private async Task Preview(CancellationToken ct)
    {
        string png = TasteFiles.Preview(session);
        TryDelete(png);
        try
        {
            await HeadlessBrowser.RenderHtml(TasteFiles.Canvas(session), PreviewWidth, PreviewHeight, PreviewScale, png, ct);
        }
        catch (BrowserException e)
        {
            Log.Error("taste preview", e);
        }
    }

    /// The AI asked as the step `name` of 실험 채팅.
    private async Task<TasteReply> Ask(string text, IReadOnlyList<string> images, string name, CancellationToken ct)
    {
        var (answer, error) = await LabAi.Ask(LabPrompts.Get("taste"), text, images, session.Ai, ct, chat.Begin(name, session.Ai));
        if (error is not null) throw new TasteException(error);
        if (answer is null) throw new OperationCanceledException(ct); // (null, null): the call was stopped
        return TasteReply.Parse(answer);
    }

    /// Writes the AI's file (and its summary) as the session's canvas, with the template's canvas.js beside it.
    private void Install(TasteReply reply)
    {
        string canvas = TasteFiles.Canvas(session);
        Directory.CreateDirectory(Path.GetDirectoryName(canvas)!);
        AtomicFile.WriteText(canvas, reply.Html!, durable: false);
        File.Copy(TasteFiles.Template(CanvasScript), Path.Combine(Path.GetDirectoryName(canvas)!, CanvasScript), overwrite: true);
        var parsed = TasteSummary.Parse(reply.Json);
        if (parsed is { IsEmpty: false }) Summary = parsed;
        else if (Summary.IsEmpty) Summary = TasteSummary.FromCanvas(reply.Html!);
        AtomicFile.WriteText(TasteFiles.Summary(session), JsonSerializer.Serialize(Summary, Json.Options), durable: false);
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

    /// The number the next round's folder gets (rounds\r00 is the measuring's).
    private int NextRound()
    {
        string rounds = Path.Combine(session.Folder, LabStore.RoundsDir);
        if (!Directory.Exists(rounds)) return 1;
        int last = Directory.GetDirectories(rounds, "r*").Select(d => int.TryParse(Path.GetFileName(d)[1..], out int n) ? n : 0).DefaultIfEmpty(0).Max();
        return last + 1;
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
    private void Finish()
    {
        chat.EndOpen(LabStatus.Stopped); // a step left open by a stop (a failure ended it already)
        progress.WriteTo(session.Options);
        session.Results.Clear();
        AddResult(TasteFiles.Canvas(session));
        AddResult(TasteFiles.Summary(session));
        AddResult(TasteFiles.Preview(session));
        save();
        Report();
    }

    private void AddResult(string file)
    {
        if (File.Exists(file)) session.Results.Add(new LabResult(Path.GetFileName(file), Path.GetRelativePath(session.Folder, file), progress.FixRound, null));
    }

    private static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("taste cleanup", e);
        }
    }
}
