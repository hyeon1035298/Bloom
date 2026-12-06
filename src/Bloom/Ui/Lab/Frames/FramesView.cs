using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Core;
using Bloom.Lab;

namespace Bloom.Ui;

/// 기기 프레임: a picture (a capture, or a file) is put in a device. The AI looks at it and gives a first draft (device,
/// orientation, background, padding), the user adjusts it with a live preview, then copies or saves a PNG. The settings
/// live in the session's Options and the saved PNGs in its Results, so reopening shows the screen as it was left.
internal sealed class FramesView : LabView
{
    private const string KeyReason = "reason";
    private const char PictureGlyph = '';
    private const double ToolIcon = 12;

    private readonly FramesStartPanel start;
    private readonly FramesWorkingPanel working = new();
    private FramesResultPanel? result;
    private CancellationTokenSource? run;
    private bool busy;
    private string? picturePath;
    private BitmapSource? picture;
    private SmoothBorder? changeKey;

    public FramesView(LabSession session, ILabHost host) : base(session, host)
    {
        Focusable = true;
        start = new FramesStartPanel(session, host);
        start.Started += () => _ = Begin();
        MouseDown += (_, _) => Focus();
        KeyDown += OnKeyDown;
        if (Started && session.Inputs.Count > 0 && Load(session.Inputs[^1])) OpenResult();
        else Present(start);
    }

    public override bool Busy => busy;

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
        return FramesPicture.Only(files).FirstOrDefault() is { } path && ChangePicture(path);
    }

    public override async Task<string?> FollowUp(string text, IReadOnlyList<string> files, CancellationToken ct)
    {
        if (result is null || picturePath is null || busy) return null;
        if (FramesPicture.Only(files).FirstOrDefault() is { } path) ChangePicture(path);
        using var source = CancellationTokenSource.CreateLinkedTokenSource(ct);
        run = source;
        busy = true;
        try
        {
            var (settings, reason, error) = await FramesAi.Revise(picturePath, text, result.Settings, Session.Ai, source.Token);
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

    /// The picture, framed as the settings now say, at the chosen output size; null before a result is shown.
    public BitmapSource? Output => result is { HasPicture: true } r && picture is not null ? FramesExport.Render(r.Settings, picture) : null;

    /// The preview drawn at once (what a queued drawing would do), for a capture of the screen.
    public void DrawNow() => result?.DrawNow();

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (Started || e.Key != Key.V || (Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
        if (start.Take(FramesPicture.FromClipboard())) e.Handled = true;
    }

    /// 시작: the picture goes into the session and the AI is asked for a first draft.
    private async Task Begin()
    {
        if (start.Picture is not { } source || busy) return;
        try
        {
            string rel = LabStore.AddInput(Session, source);
            if (!Load(rel))
            {
                Host.Toast(Tr("그림을 읽지 못했습니다", "Could not read the picture"));
                return;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("frames input", e);
            Host.Toast(Tr("그림을 가져오지 못했습니다", "Could not take the picture"));
            return;
        }
        if (Session.Title.Length == 0) Session.Title = Path.GetFileNameWithoutExtension(source);
        await Draft();
    }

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
        try
        {
            var (settings, reason, error) = await FramesAi.Draft(picturePath, picture.PixelWidth, picture.PixelHeight, FramesSettings.Read(Session.Options), Session.Ai, source.Token);
            if (source.IsCancellationRequested)
            {
                Session.Status = LabStatus.Stopped;
            }
            else if (settings is null)
            {
                Session.Status = LabStatus.Failed;
                Session.Error = error;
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
        var image = FramesPicture.Load(path);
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
            result.ShowMissing(Session.Status == LabStatus.Stopped ? Tr("중지했습니다", "Stopped") : Session.Error, () => _ = Draft());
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

    /// 그림 바꾸기: another picture in the same frame; the first draft is not asked for again.
    private bool ChangePicture(string path)
    {
        try
        {
            if (!Load(LabStore.AddInput(Session, path)))
            {
                Host.Toast(Tr("그림을 읽지 못했습니다", "Could not read the picture"));
                return false;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("frames input", e);
            Host.Toast(Tr("그림을 가져오지 못했습니다", "Could not take the picture"));
            return false;
        }
        result?.SetPicture(picture!);
        Host.Saved(Session);
        return true;
    }

    private void Present(UIElement panel)
    {
        Children.Clear();
        Children.Add(panel);
    }

    private SmoothBorder ChangeKey()
    {
        if (changeKey is not null) return changeKey;
        var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var glyph = Theme.Glyph(PictureGlyph, ToolIcon, Theme.P.TextDim);
        glyph.Margin = new Thickness(0, 0, 7, 0);
        line.Children.Add(glyph);
        line.Children.Add(Theme.T(Tr("그림 바꾸기", "Change picture"), 12, Theme.P.TextDim, Theme.Regular, false));
        changeKey = new SmoothBorder
        {
            Height = 28,
            Role = () => Radii.Control(8, 28),
            Padding = new Thickness(10, 0, 10, 0),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            Child = line,
        };
        changeKey.MouseEnter += (_, _) => changeKey.Background = Theme.P.Hover;
        changeKey.MouseLeave += (_, _) => changeKey.Background = Brushes.Transparent;
        changeKey.MouseLeftButtonUp += (_, e) =>
        {
            if (!busy && FramesPicture.Pick(Host.Owner) is { } path) ChangePicture(path);
            e.Handled = true;
        };
        return changeKey;
    }
}
