using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Bloom.Core;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// The screen of Image to Prompt: the start panel (reference picture, example prompt, model, 반복 횟수),
/// then the result (the reference with its measured colours, the prompts as one line or layers, drawing from them). The
/// reference is measured on this PC, the AI is asked once for the prompts, and a reopened session reads what was saved.
internal sealed class ImagePromptView : LabView
{
    private const string ReferenceOption = "reference", ExampleOption = "example";
    private const string PromptsResult = "prompt", GridResult = "grid";
    private const int TitleMax = 40;
    private static readonly Thickness StartMargin = new(32, 28, 32, 0);

    private readonly LabGhostButton again;
    private ImagePromptStart? start;
    private ImagePromptResultPane? pane;
    private ImagePromptDoc? doc;
    private ReferenceMeasure? measure;
    private CancellationTokenSource? run;

    public ImagePromptView(LabSession session, ILabHost host) : base(session, host)
    {
        again = new LabGhostButton(G.Restart, Tr("다시 하기", "Run again"), Again);
        if (Started) OpenSaved();
        else ShowStart();
    }

    public override bool Busy => run is not null;

    public override Thickness StartInset => StartMargin;

    public override IReadOnlyList<FrameworkElement> BarTools => Started ? new FrameworkElement[] { again } : Array.Empty<FrameworkElement>();

    public override void Stop() => run?.Cancel();

    public override bool Accept(IReadOnlyList<string> files) => !Started && start is not null && start.SetReference(files);

    public override bool StartNow()
    {
        if (Started || start?.Reference is null) return false;
        Begin();
        return Started;
    }

    public override async Task<string?> FollowUp(string text, IReadOnlyList<string> files, CancellationToken ct)
    {
        if (doc is null || pane is null || Busy) return null;
        using var source = CancellationTokenSource.CreateLinkedTokenSource(ct);
        run = source;
        try
        {
            var (answer, error) = await ImagePromptAi.Revise(Session.Ai, doc, text, ReferenceFile, files.Where(PictureFiles.IsPicture).ToList(), source.Token,
                LabChat.Of(Session).Begin(Tr("고쳐 쓰기", "Revise"), Session.Ai));
            source.Token.ThrowIfCancellationRequested();
            if (answer is null) return error;
            doc.Take(answer);
            doc.Save(Session);
            pane.ShowDoc(doc);
            Host.Saved(Session);
            return answer.Reply ?? Tr("프롬프트를 고쳤습니다.", "Prompts updated.");
        }
        finally
        {
            run = null;
        }
    }

    private string ReferenceFile => Session.Options.TryGetValue(ReferenceOption, out string? rel) ? Path.Combine(Session.Folder, rel) : "";

    private void ShowStart()
    {
        start = new ImagePromptStart(Session, Host.Owner) { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Top, MaxWidth = 1240, Margin = StartMargin };
        start.StartRequested += Begin;
        Children.Clear();
        Children.Add(start);
    }

    /// A session opened again: the saved prompts and pictures, or what stopped it.
    private void OpenSaved()
    {
        doc = ImagePromptDoc.Load(Session);
        var palette = doc?.Palette ?? new List<PaletteShare>();
        ShowPane(palette);
        if (doc is not null)
        {
            pane!.ShowDoc(doc);
            pane.ShowPictures(Session.Results.Where(ImagePromptDrawer.IsPicture));
        }
        else pane!.ShowFailure(Session.Error ?? Tr("정지됨. 다시 시도하세요.", "Stopped. Please try again."));
    }

    private void ShowPane(IReadOnlyList<PaletteShare> palette)
    {
        pane = new ImagePromptResultPane(Session, Host, ReferenceFile, palette);
        pane.DrawRequested += engine => _ = Draw(engine);
        pane.RetryRequested += Again;
        Children.Clear();
        Children.Add(pane);
    }

    /// 시작: the pictures go into the session, the result takes the place of the start panel and the AI is asked.
    private void Begin()
    {
        if (start?.Reference is not { } file) return;
        string? rel = PictureFiles.AddTo(Session, file);
        if (rel is null)
        {
            Host.Toast(Tr("이미지를 읽지 못했습니다.", "Could not read the picture."));
            return;
        }
        Session.Options[ReferenceOption] = rel;
        if (start.Example.Length > 0) Session.Options[ExampleOption] = start.Example;
        string stem = Path.GetFileNameWithoutExtension(file);
        Session.Title = stem.Length > TitleMax ? stem[..TitleMax] : stem;
        start = null;
        ShowPane(Array.Empty<PaletteShare>());
        Host.Relayout(this);
        _ = Analyze();
    }

    /// 다시 하기: the same inputs, a new run; what the earlier one made is dropped.
    private void Again()
    {
        if (Busy || pane is null) return;
        Session.Results.Clear();
        string rounds = Path.Combine(Session.Folder, LabStore.RoundsDir);
        DataWipe.Delete(rounds);
        Directory.CreateDirectory(rounds);
        doc = null;
        pane.ShowPictures(Array.Empty<LabResult>());
        _ = Analyze();
    }

    private async Task Analyze()
    {
        using var source = new CancellationTokenSource();
        run = source;
        var token = source.Token;
        Session.Status = LabStatus.Running;
        Session.Error = null;
        Host.Saved(Session);
        pane!.ShowRunning(DateTime.Now);
        again.Opacity = 0.45;
        string? failure = null;
        var chat = LabChat.Of(Session);
        chat.NewRun();
        try
        {
            string reference = ReferenceFile;
            measure = await Task.Run(() => ReferenceMeasure.Read(reference), token);
            if (measure is not null) pane.SetPalette(measure.Palette);
            string grid = Path.Combine(Session.Folder, LabStore.OutputsDir, "grid.png");
            if (!GridCopy.Write(reference, grid)) throw new IOException(Tr("이미지를 읽지 못했습니다.", "Could not read the picture."));
            string? example = Session.Options.GetValueOrDefault(ExampleOption);
            var (answer, error) = await ImagePromptAi.Analyze(Session.Ai, reference, grid, measure, example, token, chat.Begin(Tr("분석", "Analyze"), Session.Ai));
            token.ThrowIfCancellationRequested();
            if (answer is null) failure = error ?? Tr("AI가 답하지 않았습니다. 다시 시도하세요.", "The AI did not respond. Please try again.");
            else Keep(answer, grid);
        }
        catch (OperationCanceledException)
        {
            Session.Status = LabStatus.Stopped;
        }
        catch (IOException e)
        {
            failure = e.Message;
        }
        catch (Exception e)
        {
            // anything else still ends the run as failed, not left running
            Log.Error("image prompt run", e);
            failure = Tr("Image to Prompt 중 문제가 생겼습니다. 다시 시도하세요.", "Something went wrong during Image to Prompt. Please try again.");
        }
        finally
        {
            run = null;
            again.Opacity = 1;
        }
        if (failure is not null)
        {
            Session.Status = LabStatus.Failed;
            Session.Error = failure;
            pane.ShowFailure(failure);
            chat.Reply(failure, failed: true);
        }
        else if (Session.Status == LabStatus.Stopped) pane.ShowFailure(Tr("정지됨. 다시 시도하세요.", "Stopped. Please try again."));
        Host.Saved(Session);
    }

    /// The answer becomes the session's result: saved as prompt.json, listed, shown.
    private void Keep(PromptAnswer answer, string grid)
    {
        doc = new ImagePromptDoc { Width = measure?.Width ?? 0, Height = measure?.Height ?? 0, Palette = measure?.Palette.ToList() ?? new List<PaletteShare>() };
        doc.Take(answer);
        doc.Save(Session);
        if (answer.Title is { Length: > 0 } title) Session.Title = title.Length > TitleMax ? title[..TitleMax] : title;
        Session.Results.RemoveAll(r => r.Name is PromptsResult or GridResult);
        Session.Results.Insert(0, new LabResult(PromptsResult, ImagePromptDoc.RelativeFile, 0, null));
        Session.Results.Insert(1, new LabResult(GridResult, Path.GetRelativePath(Session.Folder, grid), 0, null));
        Session.Status = LabStatus.Done;
        pane!.ShowDoc(doc);
    }

    /// 그리기: one picture by ChatGPT, or Claude's drawings, added to the list as they come.
    private async Task Draw(string engine)
    {
        if (Busy || doc is null || pane is null) return;
        using var source = new CancellationTokenSource();
        run = source;
        Session.Status = LabStatus.Running;
        Host.Saved(Session);
        string prompt = doc.TextOf(pane.LayersShown);
        void Added(LabResult r)
        {
            pane.AddPicture(r);
            Host.Saved(Session);
        }
        pane.SetDrawing(engine == "chatgpt" ? Tr("ChatGPT가 그리는 중", "ChatGPT is drawing") : Tr("Claude가 코드로 그리는 중", "Claude is drawing in code"));
        string? error;
        try
        {
            error = engine == "chatgpt"
                ? await ImagePromptDrawer.WithChatGpt(Session, prompt, Added, source.Token)
                : await ImagePromptDrawer.WithClaude(Session, doc, prompt, ReferenceFile, Session.Rounds, Added, source.Token);
            if (source.IsCancellationRequested) error = null;
        }
        finally
        {
            Session.Status = LabStatus.Done;
            run = null;
        }
        pane.SetDrawing(null, error);
        LabChat.Of(Session).Reply(error, failed: true);
        Host.Saved(Session);
    }
}
