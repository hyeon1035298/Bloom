using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using Bloom.Core;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// The screen of Device Frames: the start (a capture), then the capture on the canvas with the device it was put in
/// beside it, the devices at the left and the settings at the right. The AI looks at the capture and gives a first
/// draft; what is changed after it is drawn at once. The settings live in the session's Options and the saved PNGs in
/// its Results, so reopening shows the screen as it was left.
internal sealed class FramesView : LabView
{
    private const string ReasonOption = "reason";

    /// The width of the small copy of the result the lists show.
    private const int CoverWidth = 400;

    private readonly StudioStage stage = new();
    private readonly StudioProps page = new();
    private readonly FramesColumn column = new();
    private readonly FramesBoards boards;
    private readonly FramesPanel panel;
    private readonly SmoothBorder change;
    private FramesStartPage? start;
    private StudioProgress? steps;
    private CancellationTokenSource? run;
    private FramesCapture? capture;
    private FramesSettings settings = new();
    private bool shown, chosen = true;

    public FramesView(LabSession session, ILabHost host) : base(session, host)
    {
        Children.Add(stage);
        boards = new FramesBoards(stage.Canvas);
        panel = new FramesPanel(page);
        panel.Changed += Take;
        panel.CopyClicked += Copy;
        panel.SaveClicked += Save;
        panel.DropWanted += () =>
        {
            stage.Canvas.Tool = StudioTool.Eyedropper;
            Touch();
        };
        column.Picked += id => Take(settings with { Device = id });
        stage.Canvas.Picked += (board, _) => Choose(board?.Id == FramesBoards.ResultId);
        change = StudioLook.Button(StudioLook.PictureGlyph, Tr("이미지 바꾸기", "Change picture"), () =>
        {
            if (!Busy && LabFileDialog.Open(Host.Owner, FramesStartPage.PickTitle, PictureFiles.Filter) is { } path) ChangePicture(path);
        });
        if (Started && session.Inputs.Count > 0 && Load(session.Inputs[^1]))
        {
            ShowResult();
            if (!File.Exists(LabCover.Path(session))) Cover(); // a job kept without one
        }
        else ShowStart();
    }

    public override bool Busy => run is not null;

    public override StudioStage Stage => stage;

    public override FrameworkElement? Choices => shown ? column.View : null;

    public override FrameworkElement Properties => page;

    public override IReadOnlyList<FrameworkElement> BarTools => shown && !Busy ? [change] : [];

    public override string? InputName => start?.Picture is { } file ? Path.GetFileNameWithoutExtension(file) : null;

    public override string? FollowUpHint => shown ? base.FollowUpHint : null;

    public override LabChosen? Chosen => shown && chosen ? new LabChosen(settings.Spec.Label, "The request is about the framed picture.", () => Choose(false)) : null;

    public override void Stop() => run?.Cancel();

    protected override void Let() => panel.Let();

    public override bool Accept(IReadOnlyList<string> files)
    {
        if (Busy) return false;
        if (start is not null) return start.Take(files);
        return PictureFiles.Only(files).FirstOrDefault() is { } path && ChangePicture(path);
    }

    /// The AI's first draft is asked for at once; a PNG (the session's result) is made only by PNG 저장.
    public override bool StartNow()
    {
        if (Busy || start?.Picture is not { } picture) return false;
        _ = Begin(picture);
        return Started;
    }

    /// The eyedropper's colour goes behind the device.
    public override bool TakeColour(string hex)
    {
        if (!shown || Busy) return false;
        Take(settings with { Background = hex });
        return true;
    }

    public override async Task<string?> FollowUp(string text, IReadOnlyList<string> files, CancellationToken ct)
    {
        if (!shown || Busy) return null;
        if (PictureFiles.Only(files).FirstOrDefault() is { } path) ChangePicture(path);
        using var source = CancellationTokenSource.CreateLinkedTokenSource(ct);
        run = source;
        var asked = settings; // the controls still work while the AI does
        try
        {
            var (next, reason, error) = await FramesAi.Revise(capture!.File, text, asked, Session.Ai, source.Token, LabChat.Of(Session).Begin(Tr("바꾸기", "Change"), Session.Ai));
            source.Token.ThrowIfCancellationRequested();
            if (next is null) return error ?? Tr("AI가 답하지 않았습니다. 다시 시도하세요.", "The AI did not respond. Please try again.");
            Take(next.ByHand(asked, settings));
            return reason ?? Tr("바꿨습니다", "Changed");
        }
        finally
        {
            run = null;
        }
    }

    // ── the start and the first draft ───────────────────────────────────────────────────────────

    private void ShowStart()
    {
        start = new FramesStartPage(Session, Host, page);
        start.StartRequested += () =>
        {
            if (start?.Picture is { } picture) _ = Begin(picture);
        };
        start.PictureChanged += () =>
        {
            if (start?.Picture is not { } picture) return;
            stage.Cover(null);
            boards.ShowCapture(new FramesCapture(picture));
            Touch();
        };
        stage.Cover(start.Place());
    }

    /// 시작: the picture goes into the session and the AI is asked for a first draft.
    private async Task Begin(string picture)
    {
        if (Busy || !TakeIn(picture)) return;
        if (Session.Title.Length == 0) Session.Title = Path.GetFileNameWithoutExtension(picture);
        start = null;
        stage.Cover(null);
        await Draft();
    }

    /// 시작 with `picture`, as the start's would (QA).
    internal Task StartForQa(string picture) => Begin(picture);

    /// Asks the AI for a first draft, then shows the result with it (or without, when the AI could not be had).
    private async Task Draft()
    {
        if (Busy || capture is not { } picture) return;
        using var source = new CancellationTokenSource();
        run = source;
        shown = false;
        Session.Status = LabStatus.Running;
        Session.Error = null;
        Host.Saved(Session);
        var chat = LabChat.Of(Session);
        chat.NewRun();
        var asked = FramesAi.Draft(picture.File, picture.Width, picture.Height, FramesSettings.Read(Session.Options), Session.Ai, source.Token, chat.Begin(Tr("프레임 고르기", "Choose frame"), Session.Ai));
        steps = new StudioProgress(Session);
        StudioPages.Running(page, steps, Stop);
        boards.ShowCapture(picture);
        Host.Relayout(this);
        try
        {
            var (draft, reason, error) = await asked;
            if (source.IsCancellationRequested) Session.Status = LabStatus.Stopped;
            else if (draft is null)
            {
                Session.Status = LabStatus.Failed;
                Session.Error = error;
                chat.Reply(error, failed: true); // not twice where the step failed with it
            }
            else
            {
                Session.Status = LabStatus.Done;
                draft.Write(Session.Options, FramesSettings.DraftPrefix);
                draft.Write(Session.Options);
                if (reason is null) Session.Options.Remove(ReasonOption);
                else Session.Options[ReasonOption] = reason;
            }
        }
        finally
        {
            run = null;
            steps.Let();
            steps = null;
        }
        ShowResult();
        Cover();
        Host.Saved(Session);
        Host.Relayout(this);
    }

    // ── the result ──────────────────────────────────────────────────────────────────────────────

    /// The result from the session's saved settings and first draft.
    private void ShowResult()
    {
        settings = FramesSettings.Read(Session.Options);
        shown = true;
        var draft = FramesSettings.HasDraft(Session.Options) ? FramesSettings.Read(Session.Options, FramesSettings.DraftPrefix) : null;
        panel.Show(settings, draft, Session.Options.GetValueOrDefault(ReasonOption), Session.Status == LabStatus.Stopped ? Tr("정지됨", "Stopped") : Session.Error,
            first => Take(first with { Scale = settings.Scale }), () => _ = Draft());
        Draw();
        Touch();
    }

    /// The canvas and the columns' marks over the settings as they are.
    private void Draw()
    {
        boards.Show(capture!, settings);
        boards.Frame(chosen);
        column.Choose(settings.Device);
        panel.SayCrop(capture!.Cropped(settings));
    }

    /// Settings changed by hand or by the AI: drawn, and kept in the session.
    private void Take(FramesSettings next)
    {
        if (!shown || capture is null) return;
        next = next.Normalized();
        if (next == settings) return;
        settings = next;
        panel.Follow(settings);
        Draw();
        settings.Write(Session.Options);
        Cover();
        Host.Saved(Session);
        Touch();
    }

    private void Choose(bool on)
    {
        if (!shown || chosen == on) return;
        chosen = on;
        boards.Frame(on);
        Touch();
    }

    /// The small copy of the result for the lists (LabCover): the session has no file of it until PNG 저장.
    private void Cover()
    {
        if (capture?.Draw(settings, CoverWidth) is not { } small) return;
        try
        {
            DeviceFrameRenderer.SavePng(small, LabCover.Path(Session));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("frames cover", e);
        }
    }

    /// 이미지 바꾸기: another picture in the same frame; the first draft is not asked for again.
    private bool ChangePicture(string path)
    {
        if (!TakeIn(path)) return false;
        Draw();
        Cover();
        Host.Saved(Session);
        Touch();
        return true;
    }

    private bool Load(string relative)
    {
        var read = new FramesCapture(Path.Combine(Session.Folder, relative));
        if (read.Width == 0) return false;
        capture = read;
        return true;
    }

    /// The picture copied into the session and read for the frame; false, and a notice why, when it can't be.
    private bool TakeIn(string path)
    {
        if (PictureFiles.AddTo(Session, path) is not { } rel)
        {
            Host.Toast(Tr("이미지를 가져오지 못했습니다", "Could not get the picture"));
            return false;
        }
        if (Load(rel)) return true;
        Host.Toast(Tr("이미지를 읽지 못했습니다", "Could not read the picture"));
        return false;
    }

    // ── taking it out ───────────────────────────────────────────────────────────────────────────

    private void Copy()
    {
        if (capture?.Take(settings) is not { } made) return;
        Host.Toast(Launch.Copied(Launch.CopyDrawn(made), LabClipboard.Done));
    }

    private void Save()
    {
        if (capture?.Take(settings) is not { } made) return;
        var result = FramesExport.Save(Host.Owner, Session, settings, made, out string? error);
        if (error is not null) Host.Toast(error);
        if (result is null) return;
        Session.Results.RemoveAll(r => r.Path.Equals(result.Path, StringComparison.OrdinalIgnoreCase));
        Session.Results.Add(result);
        Host.Saved(Session);
        Host.Toast(Tr("저장됨", "Saved"));
    }

    internal override bool ChooseForQa()
    {
        if (!shown) return false;
        Take(settings with { Device = "macbook-pro-14", Background = FramesSettings.Transparent });
        return true;
    }
}
