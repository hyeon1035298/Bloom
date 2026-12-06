using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// The frame experiment's result, in direction A's centred column: the AI's first-draft line over a live preview and
/// the adjusting column. The preview is drawn again at low priority after every change, so a run of changes (a drag
/// through the list, a follow-up) costs one drawing.
internal sealed class FramesResultPanel : Grid
{
    /// The preview is drawn this many pixels wide whatever the output's size.
    public const int PreviewWidth = 1100;

    private const double ContentMaxWidth = 1500, ControlsWidth = 340, Gap = 24, Side = 24;

    private readonly ILabHost host;
    private readonly LabSession session;
    private readonly FramesAiLine line = new();
    private readonly FramesPreview preview = new();
    private readonly FramesControls controls = new();
    private BitmapSource? picture;
    private bool drawQueued;

    /// The settings changed by the user's hand: the view keeps them in the session.
    public event Action<FramesSettings>? SettingsChanged;

    /// A result was made (a saved PNG).
    public event Action<LabResult>? Saved;

    public FramesResultPanel(ILabHost host, LabSession session)
    {
        this.host = host;
        this.session = session;
        MaxWidth = ContentMaxWidth;
        Margin = new Thickness(Side, 14, Side, Side);
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ControlsWidth) });

        SetColumnSpan(line, 2);
        line.Margin = new Thickness(0, 0, 0, 10);
        Children.Add(line);
        SetRow(preview, 1);
        preview.Margin = new Thickness(0, 0, Gap, 0);
        Children.Add(preview);
        SetRow(controls, 1);
        SetColumn(controls, 1);
        Children.Add(controls);

        controls.Changed += s =>
        {
            Redraw();
            SettingsChanged?.Invoke(s);
        };
        controls.CopyClicked += Copy;
        controls.SaveClicked += Save;
    }

    public FramesSettings Settings => controls.Settings;

    public bool HasPicture => picture is not null;

    /// Sets the controls (nothing raised) and draws the preview.
    public void Show(FramesSettings s)
    {
        controls.Show(s);
        Redraw();
    }

    /// The picture to frame; the settings stay.
    public void SetPicture(BitmapSource image)
    {
        picture = image;
        Redraw();
    }

    public void ShowDraft(FramesSettings draft, string? reason, Action revert) => line.ShowDraft(draft, reason, revert);

    public void ShowMissing(string? why, Action again) => line.ShowMissing(why, again);

    /// Draws the preview now, ahead of a queued drawing.
    public void DrawNow()
    {
        drawQueued = false;
        if (picture is null) return;
        var s = controls.Settings;
        var options = s.ToOptions(PreviewWidth);
        preview.Show(DeviceFrameRenderer.Render(s.Spec, s.Turned, picture, options), FramesExport.SizeText(s));
        controls.ShowPixels(FramesExport.SizeText(s));
        controls.ShowCrop(DeviceFrameRenderer.Fit(s.Spec, s.Turned, picture, options).Cropped);
    }

    private void Redraw()
    {
        if (drawQueued) return;
        drawQueued = true;
        Dispatcher.BeginInvoke(DrawNow, DispatcherPriority.Background);
    }

    private void Copy()
    {
        if (picture is null) return;
        bool ok = Launch.CopyDrawn(FramesExport.Render(controls.Settings, picture));
        host.Toast(Launch.Copied(ok, Tr("복사했습니다", "Copied")));
    }

    private void Save()
    {
        if (picture is null) return;
        var s = controls.Settings;
        var result = FramesExport.Save(host.Owner, session, s, FramesExport.Render(s, picture), out string? error);
        if (error is not null) host.Toast(error);
        if (result is null) return;
        Saved?.Invoke(result);
        host.Toast(Tr("저장했습니다", "Saved"));
    }
}
