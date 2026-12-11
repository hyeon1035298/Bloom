using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Bloom.Core;
using Bloom.Lab;

namespace Bloom.Ui;

/// Device Frames: a picture (a capture, or a file) is put in a device. The AI looks at it and gives a first draft (device,
/// orientation, background, padding), the user adjusts it with a live preview, then copies or saves a PNG. The settings
/// live in the session's Options and the saved PNGs in its Results, so reopening shows the screen as it was left.
internal sealed class FramesView : LabView
{
    private const string KeyReason = "reason";
    private const char PictureGlyph = '';
    private const double ToolIcon = 12;

    private readonly FramesStartPanel start;
    private readonly LabWorkingPanel working = new(Tr("AI가 기기와 배경을 고르고 있습니다", "The AI is choosing a device and background"));
    private FramesResultPanel? result;
    private CancellationTokenSource? run;
    private bool busy;
    private string? picturePath;
    private BitmapSource? picture;
    private LabGhostButton? changeKey;

    public FramesView(LabSession session, ILabHost host) : base(session, host)
    {
        start = new FramesStartPanel(session, host);
        start.Started += () => _ = Begin();
        if (Started && session.Inputs.Count > 0 && Load(session.Inputs[^1])) OpenResult();
        else Present(start);
    }

    public override bool Busy => busy;

    public override Thickness StartInset => FramesStartPanel.PageMargin;

    public override IReadOnlyList<FrameworkElement> BarTools => Started && result is not null ? [ChangeKey()] : Array.Empty<FrameworkElement>();

    public override void Stop()
    {
        var current = run;
        if (current is null) return;
        try
        {
            current.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // the run just ended
        }
    }

    public override bool Accept(IReadOnlyList<string> files)
    {
        if (busy) return false;
        if (!Started) return start.Take(files);
        return PictureFiles.Only(files).FirstOrDefault() is { } path && ChangePicture(path);
    }

    /// The AI's first draft is asked for at once; a PNG (the session's result) is made only by PNG 저장.
    public override bool StartNow()
    {
        if (busy || Started || start.Picture is null) return false;
        _ = Begin();
        return Started;
    }

    public override async Task<string?> FollowUp(string text, IReadOnlyList<string> files, CancellationToken ct)
    {
        if (result is null || picturePath is null || busy) return null;
        if (PictureFiles.Only(files).FirstOrDefault() is { } path) ChangePicture(path);
        using var source = CancellationTokenSource.CreateLinkedTokenSource(ct);
        run = source;
        busy = true;
        try
        {
            var (settings, reason, error) = await FramesAi.Revise(picturePath, text, result.Settings, Session.Ai, source.Token, LabChat.Of(Session).Begin(Tr("바꾸기", "Change"), Session.Ai));
            source.Token.ThrowIfCancellationRequested();
            if (settings is null) return error ?? Tr("AI의 답을 받지 못했습니다", "No answer from the AI");
            result.Show(settings);
            Keep(settings);
            return reason ?? Tr("바꿨습니다", "Changed");
        }
        finally
        {
            busy = false;
            run = null;
        }
    }

    /// 시작: the picture goes into the session and the AI is asked for a first draft.
    private Task Begin() => start.Picture is { } source ? Start(source) : Task.CompletedTask;

    private async Task Start(string source)
    {
        if (busy || !TakeIn(source)) return;
        if (Session.Title.Length == 0) Session.Title = Path.GetFileNameWithoutExtension(source);
        await Draft();
    }

    /// 시작 with `picture`, as the start panel's would (QA).
    internal Task StartForQa(string picture) => Start(picture);

    /// Asks the AI for a first draft, then shows the result with it (or without, when the AI could not be had).
    private async Task Draft()
    {
        if (picturePath is null || picture is null) return;
        using var source = new CancellationTokenSource();
        run = source;
        busy = true;
        Session.Status = LabStatus.Running;
        Session.Error = null;
        Host.Saved(Session);
        Host.Relayout(this);
        working.Show(picture);
        Present(working);
        var chat = LabChat.Of(Session);
        chat.NewRun();
        try
        {
            var (settings, reason, error) = await FramesAi.Draft(picturePath, picture.PixelWidth, picture.PixelHeight, FramesSettings.Read(Session.Options), Session.Ai, source.Token,
                chat.Begin(Tr("프레임 고르기", "Choose frame"), Session.Ai));
            if (source.IsCancellationRequested)
            {
                Session.Status = LabStatus.Stopped;
            }
            else if (settings is null)
            {
                Session.Status = LabStatus.Failed;
                Session.Error = error;
                chat.Reply(error, failed: true); // not twice where the step failed with it
            }
            else
            {
                Session.Status = LabStatus.Done;
                settings.Write(Session.Options, FramesSettings.DraftPrefix);
                settings.Write(Session.Options);
                if (reason is null) Session.Options.Remove(KeyReason);
                else Session.Options[KeyReason] = reason;
            }
        }
        finally
        {
            busy = false;
            run = null;
            working.Rest();
        }
        Host.Saved(Session);
        OpenResult();
    }

    private bool Load(string rel)
    {
        string path = Path.Combine(Session.Folder, rel);
        var image = PictureFiles.Load(path);
        if (image is null) return false;
        picturePath = path;
        picture = image;
        return true;
    }

    /// The result screen from the session's saved settings and first draft.
    private void OpenResult()
    {
        if (picture is null)
        {
            Present(start);
            return;
        }
        if (result is null)
        {
            result = new FramesResultPanel(Host, Session);
            result.SettingsChanged += Keep;
            result.Saved += Add;
        }
        result.SetPicture(picture);
        result.Show(FramesSettings.Read(Session.Options));
        if (FramesSettings.HasDraft(Session.Options))
        {
            var draft = FramesSettings.Read(Session.Options, FramesSettings.DraftPrefix);
            result.ShowDraft(draft, Session.Options.GetValueOrDefault(KeyReason), () => Restore(draft));
        }
        else
        {
            result.ShowMissing(Session.Status == LabStatus.Stopped ? Tr("정지됨", "Stopped") : Session.Error, () => _ = Draft());
        }
        Present(result);
        Host.Relayout(this);
    }

    /// 첫 안으로 되돌리기: the draft's choices back, the output size as it is.
    private void Restore(FramesSettings draft)
    {
        if (result is null) return;
        var back = draft with { Scale = result.Settings.Scale };
        result.Show(back);
        Keep(back);
    }

    private void Keep(FramesSettings s)
    {
        s.Write(Session.Options);
        Host.Saved(Session);
    }

    private void Add(LabResult made)
    {
        Session.Results.RemoveAll(r => r.Path.Equals(made.Path, StringComparison.OrdinalIgnoreCase));
        Session.Results.Add(made);
        Host.Saved(Session);
    }

    /// 이미지 바꾸기: another picture in the same frame; the first draft is not asked for again.
    private bool ChangePicture(string path)
    {
        if (!TakeIn(path)) return false;
        result?.SetPicture(picture!);
        Host.Saved(Session);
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

    private void Present(UIElement panel)
    {
        Children.Clear();
        Children.Add(panel);
    }

    private LabGhostButton ChangeKey() => changeKey ??= new LabGhostButton(PictureGlyph, Tr("이미지 바꾸기", "Change picture"), () =>
    {
        if (!busy && LabFileDialog.Open(Host.Owner, FramesStartPanel.PickTitle, PictureFiles.Filter) is { } path) ChangePicture(path);
    });
}
