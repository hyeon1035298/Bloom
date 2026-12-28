using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using Bloom.Core;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// The screen of Image to Prompt: the start (the reference picture, an example prompt, the AI), then the reference on
/// the canvas with its layers listed at the left and the chosen one's place, colour and prompt at the right, and beside
/// it the pictures drawn from the prompts. The reference is measured on this PC, the AI is asked once for the prompts,
/// and a reopened session reads what was saved.
internal sealed class ImagePromptView : LabView
{
    private const string ReferenceOption = "reference", ExampleOption = "example";
    private const string PromptsResult = "prompt", GridResult = "grid";
    private const int TitleMax = 40;

    /// How wide the reference is read for the layers' small pictures.
    private const int SmallWidth = 320;

    private readonly StudioStage stage = new(percent: true);
    private readonly StudioProps page = new();
    private readonly PromptColumn column;
    private readonly PromptDrawBoard drawing;
    private readonly PromptBoards boards;
    private readonly PromptPanel panel;
    private readonly SmoothBorder again;
    private PromptStart? start;
    private StudioProgress? steps;
    private ImagePromptDoc? doc;
    private ReferenceMeasure? measure;
    private BitmapSource? small;
    private CancellationTokenSource? run;

    /// What is chosen: a layer's id, or a drawn picture's name.
    private string? layer, picture;

    public ImagePromptView(LabSession session, ILabHost host) : base(session, host)
    {
        Children.Add(stage);
        column = new PromptColumn(hex => LabClipboard.Text(host, hex));
        column.Picked += Choose;
        drawing = new PromptDrawBoard(host);
        drawing.DrawRequested += engine => _ = Draw(engine);
        boards = new PromptBoards(stage.Canvas, drawing);
        panel = new PromptPanel(page, host)
        {
            Edit = (id, change) => doc?.Layer(id) is { } l && Edit(change(l)),
            DropWanted = () =>
            {
                stage.Canvas.Tool = StudioTool.Eyedropper;
                Touch();
            },
        };
        stage.Canvas.Picked += (board, key) =>
        {
            if (doc is null || steps is not null) return;
            if (board is null) ChooseNothing();
            else if (key is not null) Choose(key);
            else if (Pictures.Any(p => p.Name == board.Id)) ChoosePicture(board.Id);
        };
        stage.Canvas.Dragged += Dragged;
        again = StudioLook.Button(G.Restart, Tr("다시 하기", "Run again"), Again);
        if (Started) OpenSaved();
        else ShowStart();
    }

    public override bool Busy => run is not null;

    public override StudioStage Stage => stage;

    public override FrameworkElement? Choices => start is { Reference: null } ? null : column.View;

    public override FrameworkElement Properties => page;

    public override IReadOnlyList<FrameworkElement> BarTools => doc is not null && !Busy ? [again] : [];

    public override string? InputName => start?.Reference is { } file ? Path.GetFileNameWithoutExtension(file) : null;

    public override string? FollowUpHint => doc is null || steps is not null ? null : base.FollowUpHint;

    public override LabChosen? Chosen
    {
        get
        {
            if (doc is null || steps is not null) return null;
            if (Layer is { } l)
            {
                string label = l.Name.Length > 0 ? $"{l.Id} {l.Name}" : l.Id;
                return new LabChosen(label, $"The request is about layer {label}, chosen on the canvas: change only that layer unless it says otherwise.", ChooseNothing);
            }
            if (Picture is { } p) return new LabChosen(PromptPanel.NameOf(p), $"The request is about picture {p.Round}, drawn from these prompts by {p.Note}; it is attached after the reference.", ChooseNothing);
            return null;
        }
    }

    private PromptLayer? Layer => layer is null ? null : doc?.Layer(layer);

    private LabResult? Picture => picture is null ? null : Pictures.FirstOrDefault(p => p.Name == picture);

    private IEnumerable<LabResult> Pictures => Session.Results.Where(ImagePromptDrawer.IsPicture);

    private string FileOf(LabResult r) => Path.Combine(Session.Folder, r.Path);

    private string ReferenceFile => Session.Options.TryGetValue(ReferenceOption, out string? rel) ? Path.Combine(Session.Folder, rel) : "";

    public override void Stop() => run?.Cancel();

    public override bool Accept(IReadOnlyList<string> files) => !Started && start is not null && start.SetReference(files);

    public override bool StartNow()
    {
        if (Started || start?.Reference is null) return false;
        Begin();
        return Started;
    }

    public override bool TakeColour(string hex)
    {
        return Layer is { Prompt.Length: > 0 } l && Edit(l.WithHex(hex));
    }

    public override async Task<string?> FollowUp(string text, IReadOnlyList<string> files, CancellationToken ct)
    {
        if (doc is null || Busy) return null;
        using var source = CancellationTokenSource.CreateLinkedTokenSource(ct);
        run = source;
        try
        {
            var attached = files.Where(PictureFiles.IsPicture).ToList();
            if (Picture is { } shown && File.Exists(FileOf(shown))) attached.Insert(0, FileOf(shown));
            var asked = doc.Layers.ToList();
            var (answer, error) = await ImagePromptAi.Revise(Session.Ai, doc, text, ReferenceFile, attached, source.Token,
                LabChat.Of(Session).Begin(Tr("고쳐 쓰기", "Revise"), Session.Ai));
            source.Token.ThrowIfCancellationRequested();
            if (answer is null) return error;
            doc.Take(answer, asked);
            doc.Save(Session);
            ShowDoc();
            Host.Saved(Session);
            return answer.Reply ?? Tr("프롬프트를 고쳤습니다.", "Prompts updated.");
        }
        finally
        {
            run = null;
        }
    }

    // ── the start ───────────────────────────────────────────────────────────────────────────────

    private void ShowStart()
    {
        start = new PromptStart(Session, Host, page);
        start.StartRequested += Begin;
        start.ReferenceChanged += TakeReference;
        stage.Cover(start.Place());
    }

    /// The picture put in stands on the canvas, and its colours are measured at once.
    private async void TakeReference()
    {
        if (start?.Reference is not { } file) return;
        stage.Cover(null);
        measure = null;
        boards.Show(file, null, [], draws: false);
        column.Show(null, [], null, null);
        Touch();
        var read = await Task.Run(() => ReferenceMeasure.Read(file));
        if (start?.Reference != file || read is null) return;
        measure = read;
        column.Show(null, read.Palette, null, null);
    }

    /// 시작: the picture goes into the session, the steps take the start's place and the AI is asked.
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
        Session.Title = Cut(Path.GetFileNameWithoutExtension(file));
        start = null;
        _ = Analyze();
        Host.Relayout(this);
    }

    private static string Cut(string title) => title.Length > TitleMax ? title[..TitleMax] : title;

    // ── the run ─────────────────────────────────────────────────────────────────────────────────

    /// 다시 하기: keep the prompts and drawings until another analysis has been saved.
    internal void Again()
    {
        if (Busy || !Started) return;
        if ((doc is not null || Session.Results.Count > 0 || File.Exists(Path.Combine(Session.Folder, ImagePromptDoc.RelativeFile)))
            && ConfirmWindow.Ask(Host.Owner, Tr("결과를 새로 만듭니다", "Make the result again?"),
                Tr("새 결과가 나오면 지금 결과와 직접 고친 내용은 사라집니다.", "The current result and your edits are replaced once the new one is ready."),
                MessageBoxResult.Cancel, (Tr("새로 만들기", "Make again"), MessageBoxResult.Yes, ButtonTone.Accent),
                (Tr("취소", "Cancel"), MessageBoxResult.Cancel, ButtonTone.Plain)) != MessageBoxResult.Yes) return;
        if (Busy || LabStore.Deleted(Session)) return;
        _ = Analyze();
        Touch();
    }

    private Task Analyze() => Analyze((grid, step, token) => ImagePromptAi.Analyze(Session.Ai, ReferenceFile, grid, measure,
        Session.Options.GetValueOrDefault(ExampleOption), token, step));

    internal async Task Analyze(Func<string, LabStep, CancellationToken, Task<(PromptAnswer? answer, string? error)>> ask)
    {
        if (Busy || Session.Status == LabStatus.Running || LabStore.Deleted(Session)) return;
        using var source = new CancellationTokenSource();
        run = source;
        var token = source.Token;
        Session.Status = LabStatus.Running;
        Session.Error = null;
        Host.Saved(Session);
        bool replacing = doc is not null || Session.Results.Count > 0;
        string? failure = null;
        var chat = LabChat.Of(Session);
        chat.NewRun();
        ShowRunning();
        try
        {
            string reference = ReferenceFile;
            if (!File.Exists(reference)) throw new IOException(Tr("이미지를 읽지 못했습니다.", "Could not read the picture."));
            if (doc is { Width: > 0, Height: > 0 }) measure ??= new ReferenceMeasure(doc.Width, doc.Height, doc.Palette);
            measure ??= await Task.Run(() => ReferenceMeasure.Read(reference), token);
            column.Show(null, measure?.Palette ?? [], null, null);
            string grid = Path.Combine(Session.Folder, LabStore.OutputsDir, "grid.png");
            // A rerun uses the same saved reference. Do not truncate its grid while asking for a new result.
            if ((!replacing || !File.Exists(grid)) && !GridCopy.Write(reference, grid)) throw new IOException(Tr("이미지를 읽지 못했습니다.", "Could not read the picture."));
            var (answer, error) = await ask(grid, chat.Begin(Tr("분석", "Analyze"), Session.Ai), token);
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
        }
        if (failure is not null)
        {
            Session.Status = LabStatus.Failed;
            Session.Error = failure;
            chat.Reply(failure, failed: true);
        }
        ShowResult();
        Host.Saved(Session);
        if (replacing && Session.Status == LabStatus.Done)
        {
            string file = Path.Combine(Session.Folder, LabStore.SessionFile);
            if (!Json.Unwritten(file) && !Json.IsBlocked(file)) DataWipe.Delete(Path.Combine(Session.Folder, LabStore.RoundsDir));
        }
    }

    /// The answer becomes the session's result: saved as prompt.json and listed.
    private void Keep(PromptAnswer answer, string grid)
    {
        var next = new ImagePromptDoc { Width = measure?.Width ?? 0, Height = measure?.Height ?? 0, Palette = measure?.Palette.ToList() ?? new List<PaletteShare>() };
        next.Take(answer);
        if (LabStore.Deleted(Session)) throw new OperationCanceledException();
        string file = Path.Combine(Session.Folder, LabStore.SessionFile);
        if (Json.Unwritten(file) || Json.IsBlocked(file) || !Json.Save(Path.Combine(Session.Folder, ImagePromptDoc.RelativeFile), next))
            throw new IOException(Tr("파일을 저장하지 못했습니다. 저장 위치와 권한을 확인하고 다시 시도하세요.", "Could not save the file. Check the destination and permissions, then try again."));
        doc = next;
        layer = picture = null;
        if (answer.Title is { Length: > 0 } title) Session.Title = Cut(title);
        Session.Results.Clear();
        Session.Results.Insert(0, new LabResult(PromptsResult, ImagePromptDoc.RelativeFile, 0, null));
        Session.Results.Insert(1, new LabResult(GridResult, Path.GetRelativePath(Session.Folder, grid), 0, null));
        Session.Status = LabStatus.Done;
    }

    /// 그리기: one picture by ChatGPT, or Claude's drawings, put beside the reference as they come.
    private async Task Draw(string engine)
    {
        if (Busy || doc is null) return;
        using var source = new CancellationTokenSource();
        run = source;
        Session.Status = LabStatus.Running;
        Host.Saved(Session);
        string prompt = doc.TextOf(drawing.FromLayers);
        void Added(LabResult r)
        {
            LayOut();
            Host.Saved(Session);
        }
        drawing.Say(engine == PromptDrawBoard.ChatGpt ? Tr("ChatGPT가 그리는 중", "ChatGPT is drawing") : Tr("Claude가 코드로 그리는 중", "Claude is drawing in code"));
        string? error;
        try
        {
            error = engine == PromptDrawBoard.ChatGpt
                ? await ImagePromptDrawer.WithChatGpt(Session, prompt, Added, source.Token)
                : await ImagePromptDrawer.WithClaude(Session, doc, prompt, ReferenceFile, Session.Rounds, Added, source.Token);
            if (source.IsCancellationRequested) error = null;
        }
        finally
        {
            Session.Status = LabStatus.Done;
            run = null;
        }
        drawing.Say(null, error);
        LabChat.Of(Session).Reply(error, failed: true);
        Host.Saved(Session);
    }

    // ── what is shown ───────────────────────────────────────────────────────────────────────────

    /// A session opened again: the saved prompts and pictures, or what stopped it.
    private void OpenSaved()
    {
        doc = ImagePromptDoc.Load(Session);
        ShowResult();
    }

    private void ShowRunning()
    {
        steps?.Let();
        steps = new StudioProgress(Session);
        StudioPages.Running(page, steps, Stop);
        boards.Show(ReferenceFile, null, [], draws: false);
        column.Show(null, measure?.Palette ?? [], null, null);
    }

    /// The prompts, or why there are none.
    private void ShowResult()
    {
        steps?.Let();
        steps = null;
        if (doc is not null)
        {
            ShowDoc();
            _ = ReadSmall();
            return;
        }
        LayOut();
        column.Show(null, measure?.Palette ?? [], null, null);
        StudioPages.Failed(page, LabKind.ImagePrompt, Session.Error ?? Tr("정지됨. 다시 시도하세요.", "Stopped. Please try again."), Again);
        Touch();
    }

    /// The reference no larger than the layers' small pictures need.
    private async Task ReadSmall()
    {
        string file = ReferenceFile;
        small ??= await Task.Run(() => PictureFiles.Load(file, SmallWidth));
        if (steps is null && doc is not null && small is not null) column.Show(doc, doc.Palette, small, layer);
    }

    private void LayOut()
    {
        boards.Show(ReferenceFile, doc, Pictures.Select(r => (r, FileOf(r))).ToList(), draws: doc is not null);
        Frame();
    }

    private void Frame()
    {
        if (doc is null) return;
        if (Picture is { } p) boards.Frame(p);
        else boards.Frame(doc, Layer);
    }

    private void ShowDoc()
    {
        column.Show(doc, doc!.Palette, small, layer);
        LayOut();
        ShowChosen();
    }

    /// The right column over what is chosen.
    private void ShowChosen()
    {
        if (doc is null) return;
        if (Layer is { } l) panel.ShowLayer(doc, l);
        else if (Picture is { } p) panel.ShowPicture(p, FileOf(p), boards.SizeOf(FileOf(p)));
        else panel.ShowAll(doc);
        if (Session.Status is LabStatus.Failed or LabStatus.Stopped)
            page.Section(Tr("멈춘 이유", "Why it stopped"), null, StudioProps.Selectable(Session.Error ?? Tr("정지됨. 다시 하기를 누르면 처음부터 다시 시작합니다.", "Stopped. Run again starts over.")));
        Touch();
    }

    // ── choosing and editing ────────────────────────────────────────────────────────────────────

    /// Chooses a layer (its row or its place on the canvas).
    private void Choose(string id) => Take(id, null);

    internal override bool ChooseForQa()
    {
        const string One = "L3";
        if (doc?.Layer(One) is null) return false;
        Choose(One);
        return true;
    }

    private void ChoosePicture(string name) => Take(null, name);

    private void ChooseNothing() => Take(null, null);

    private void Take(string? nextLayer, string? nextPicture)
    {
        if (doc is null || steps is not null) return;
        (layer, picture) = (nextLayer, nextPicture);
        column.Choose(layer);
        Frame();
        ShowChosen();
    }

    /// A layer typed into or given another colour or place: kept, and shown wherever it stands. The right column's
    /// fields stay where they are (one may be typed in); false when `next` is no layer.
    private bool Edit(PromptLayer? next)
    {
        if (doc is null || steps is not null || next is null) return false;
        bool filled = doc.Layer(next.Id) is { Prompt.Length: 0 } && next.Prompt.Length > 0;
        doc.Put(next);
        doc.Save(Session);
        column.Show(doc, doc.Palette, small, layer);
        Frame();
        if (next.Id != layer) return true; // its field was left by choosing another: the right column shows that one
        if (filled) ShowChosen();
        else panel.Refresh(doc, next);
        return true;
    }

    private void Dragged(StudioSelection moved, bool done)
    {
        if (Layer is not { } l || PromptBoards.BoxOf(moved) is not { } box) return;
        panel.Moving(box);
        if (done) Edit(l with { Box = box });
    }
}
