using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Lab;

namespace Bloom.Ui;

/// First use of 글자 QA: the measuring engine is not on this PC yet. Offers 설치 with the download's size, shows the
/// progress with 취소 while it runs and the reason when it fails; `Installed` fires once the engine is in place.
internal sealed class TypeQaInstallCard : ContentControl
{
    /// The release zip's size in MB (typeqa-engine-<version>-win-x64.zip), shown before the download.
    public const int DownloadMb = 78;

    private const double BarWidth = 320, BarHeight = 6;

    private readonly StackPanel body = new();
    private CancellationTokenSource? cts;

    public event Action? Installed;

    public TypeQaInstallCard()
    {
        Content = TypeQaLook.Card(body, new Thickness(24, 22, 24, 22));
        Idle(null);
    }

    public bool Busy => cts is not null;

    public void Stop() => cts?.Cancel();

    private void Idle(string? error)
    {
        body.Children.Clear();
        body.Children.Add(TypeQaLook.Text(Tr("글자 QA 엔진 설치", "Install the type QA engine"), 15, Theme.P.Text, Theme.Semi));
        var line = TypeQaLook.Text(Tr($"글자를 재는 엔진을 처음 한 번 내려받습니다 · 약 {DownloadMb} MB", $"The measuring engine is downloaded once · about {DownloadMb} MB"), TypeQaLook.Body, Theme.P.TextDim);
        line.Margin = new Thickness(0, 6, 0, 16);
        body.Children.Add(line);
        var install = TypeQaLook.Primary(Tr("설치", "Install"), Install);
        install.HorizontalAlignment = HorizontalAlignment.Left;
        body.Children.Add(install);
        if (error is null) return;
        var why = TypeQaLook.Text(error, TypeQaLook.Small, Theme.P.Danger);
        why.Margin = new Thickness(0, 12, 0, 0);
        body.Children.Add(why);
    }

    private async void Install()
    {
        if (cts is not null) return;
        cts = new CancellationTokenSource();
        var fill = new Border { Width = 0, Height = BarHeight, Background = Theme.P.Accent, CornerRadius = new CornerRadius(BarHeight / 2), HorizontalAlignment = HorizontalAlignment.Left };
        var track = new Border { Width = BarWidth, Height = BarHeight, Background = Theme.P.Track, CornerRadius = new CornerRadius(BarHeight / 2), Child = fill, HorizontalAlignment = HorizontalAlignment.Left };
        var shown = TypeQaLook.Text(Tr("내려받는 중 0%", "Downloading 0%"), TypeQaLook.Small, Theme.P.TextDim);
        body.Children.Clear();
        body.Children.Add(TypeQaLook.Text(Tr("글자 QA 엔진 설치", "Install the type QA engine"), 15, Theme.P.Text, Theme.Semi));
        shown.Margin = new Thickness(0, 6, 0, 12);
        body.Children.Add(shown);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        track.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(track);
        var cancel = new LabGhostButton(null, Tr("취소", "Cancel"), () => cts?.Cancel());
        cancel.Margin = new Thickness(12, 0, 0, 0);
        row.Children.Add(cancel);
        body.Children.Add(row);
        var progress = new Progress<double>(v =>
        {
            fill.Width = BarWidth * Math.Clamp(v, 0, 1);
            int percent = (int)Math.Round(Math.Clamp(v, 0, 1) * 100);
            shown.Text = Tr($"내려받는 중 {percent}%", $"Downloading {percent}%");
        });
        string? error;
        try
        {
            error = await TypeQaEngine.Install(progress, cts.Token);
        }
        catch (OperationCanceledException)
        {
            error = Tr("설치를 취소했습니다", "Install cancelled");
        }
        finally
        {
            cts.Dispose();
            cts = null;
        }
        if (error is null && TypeQaEngine.Installed) Installed?.Invoke();
        else Idle(error);
    }
}
