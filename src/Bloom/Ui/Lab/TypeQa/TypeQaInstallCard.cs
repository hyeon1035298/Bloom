using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Bloom.Lab;

namespace Bloom.Ui;

/// First use of Type QA: the measuring engine is not on this PC yet. In the middle of the canvas it offers 설치 with the
/// download's size, shows the progress with 취소 while it runs and the reason when it fails; `Installed` fires once the
/// engine is in place.
internal sealed class TypeQaInstallCard : ContentControl
{
    /// The release zip's size in MB (typeqa-engine-<version>-win-x64.zip), shown before the download.
    public const int DownloadMb = 78;

    private const double Wide = 400;

    private readonly StackPanel body = new();
    private CancellationTokenSource? cts;

    public event Action? Installed;

    public TypeQaInstallCard()
    {
        Focusable = false;
        VerticalAlignment = VerticalAlignment.Center;
        HorizontalAlignment = HorizontalAlignment.Center;
        Margin = new Thickness(20);
        Content = new SmoothBorder { Child = body, MaxWidth = Wide, Background = Theme.P.Card, Role = () => Radii.Card, Padding = new Thickness(24, 22, 24, 22) };
        Idle(null);
    }

    public bool Busy => cts is not null;

    public void Stop() => cts?.Cancel();

    private void Head(TextBlock line)
    {
        body.Children.Clear();
        body.Children.Add(Theme.T(Tr("Type QA 엔진 설치", "Install Type QA engine"), TextSize.Row, Theme.P.Text, Theme.Semi));
        line.Margin = new Thickness(0, 6, 0, 16);
        body.Children.Add(line);
    }

    private void Idle(string? error)
    {
        Head(StudioProps.Words(Tr($"글자를 재는 엔진을 한 번 내려받습니다. 약 {DownloadMb} MB", $"Downloads the measuring engine once, about {DownloadMb} MB")));
        body.Children.Add(StudioLook.Big(null, Tr("설치", "Install"), Install));
        if (error is null) return;
        var why = StudioProps.Words(error);
        why.Foreground = Theme.P.Warn;
        why.Margin = new Thickness(0, 12, 0, 0);
        body.Children.Add(why);
    }

    /// Shows the download without starting it. The capture can give it a share directly.
    internal Action<double> Download()
    {
        Head(StudioProps.Words(Tr("다운로드 중", "Downloading")));
        var row = new DockPanel();
        var shown = Theme.T("0%", TextSize.Aside, Theme.P.Text, Theme.Regular, false);
        Typography.SetNumeralAlignment(shown, FontNumeralAlignment.Tabular);
        shown.Margin = new Thickness(10, 0, 0, 0);
        DockPanel.SetDock(shown, Dock.Right);
        row.Children.Add(shown);
        var done = new GaugeBar(10) { VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(done);
        body.Children.Add(row);
        var cancel = StudioLook.Big(null, Tr("취소", "Cancel"), () => cts?.Cancel(), main: false);
        cancel.Margin = new Thickness(0, 16, 0, 0);
        body.Children.Add(cancel);
        return v =>
        {
            done.Share = v;
            shown.Text = $"{Math.Round(Math.Clamp(v, 0, 1) * 100)}%";
        };
    }

    private async void Install()
    {
        if (cts is not null) return;
        cts = new CancellationTokenSource();
        var progress = new Progress<double>(Download());
        string? error;
        try
        {
            error = await TypeQaEngine.Install(progress, cts.Token);
        }
        catch (OperationCanceledException)
        {
            error = Tr("설치 취소됨", "Install canceled");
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
