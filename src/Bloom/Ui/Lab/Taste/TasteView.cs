using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// The Extract Taste screen (LabKind.Taste): a row for the source (URL, picture or video), the model, 반복 횟수 and 시작; the stage line
/// 측정 → 쓰기 → 검사 → 고치기; then the colour, font, type-scale and rules cards with the canvas preview. The run is TasteRunner's;
/// this draws where it stands and what it made. A saved session shows its result as it was left.
internal sealed class TasteView : LabView
{
    private const double MaxContentWidth = 1480, SideMargin = 24, TopMargin = 22, DropMaxWidth = 760, Gap = 10, HintHeight = 18;

    /// The working panel sits this far under the stage line; its picture is decoded no wider than twice its 360 px.
    private const double WorkingTop = 48;

    private const int ThumbDecodeWidth = 720;
    private static readonly Thickness PageMargin = new(SideMargin, TopMargin, SideMargin, SideMargin);

    private readonly TasteStartRow row;
    private readonly TasteStageLine stages = new();
    private readonly TasteDropZone drop = new();
    private readonly TextBlock hint = Theme.T("", 12, Theme.P.TextFaint, Theme.Regular, false);
    private readonly StackPanel body = new();
    private readonly LabWorkingPanel working = new() { Margin = new Thickness(0, WorkingTop, 0, 0) };
    private readonly TasteRunner runner;
    private readonly LabGhostButton openButton, againButton;
    private TasteProgress progress;
    private CancellationTokenSource? stop;
    private bool running;

    public TasteView(LabSession session, ILabHost host) : base(session, host)
    {
        row = new TasteStartRow(session);
        runner = new TasteRunner(session, OnProgress, () => Host.Saved(Session));
        progress = TasteProgress.From(session);
        openButton = new LabGhostButton(G.NewWindow, Tr("브라우저에서 열기", "Open in browser"), OpenCanvas);
        againButton = new LabGhostButton(G.Refresh, Tr("다시 하기", "Run again"), Again);
        hint.TextWrapping = TextWrapping.Wrap;
        hint.MinHeight = HintHeight;
        hint.Margin = new Thickness(2, 8, 0, 0);
        var column = new StackPanel { MaxWidth = MaxContentWidth, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = PageMargin };
        stages.Margin = new Thickness(0, Gap, 0, 0);
        body.Margin = new Thickness(0, Gap + 2, 0, 0);
        column.Children.Add(row);
        column.Children.Add(hint);
        column.Children.Add(stages);
        column.Children.Add(body);
        Children.Add(new ScrollViewer
        {
            Content = column,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Focusable = false,
            Template = Launcher.ThinScroll(),
        });
        row.SourceChanged += OnSourceChanged;
        row.Edited += UpdateReady;
        row.Started += Begin;
        drop.Chosen += file =>
        {
            row.SetFile(file);
            UpdateReady();
        };
        if (Started) Restore();
        else
        {
            row.SetFile(null);
            UpdateReady();
        }
        Draw();
    }

    public override bool Busy => running;

    public override Thickness StartInset => PageMargin;

    public override IReadOnlyList<FrameworkElement> BarTools
    {
        get
        {
            var tools = new List<FrameworkElement>();
            if (Started && !running) tools.Add(againButton);
            if (CanvasExists) tools.Add(openButton);
            return tools;
        }
    }

    public override void Stop() => stop?.Cancel();

    public override bool Accept(IReadOnlyList<string> files)
    {
        if (Started || running) return false;
        var kind = files.Select(TasteMedia.Kind).FirstOrDefault(k => k is not null);
        if (kind is not { } k || TasteMedia.First(files, k) is not { } file) return false;
        row.Source = k;
        OnSourceChanged();
        drop.Set(file);
        return true;
    }

    public override bool StartNow()
    {
        if (!row.CanStart) return false;
        Begin();
        return Started;
    }

    public override bool AcceptAddress(string address)
    {
        if (Started || running) return false;
        row.Source = TasteSource.Url;
        OnSourceChanged();
        row.Address.Text = address;
        UpdateReady();
        return true;
    }

    public override async Task<string?> FollowUp(string text, IReadOnlyList<string> files, CancellationToken ct)
    {
        if (running || !CanvasExists) return null;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
        stop = linked;
        running = true;
        working.Show(InputPicture(), DateTime.Now);
        Host.Relayout(this);
        try
        {
            return await runner.Change(text, files, linked.Token);
        }
        finally
        {
            running = false;
            Host.Saved(Session); // the runner's last save came while still busy: a screen left off-screen is let go now
            working.Rest();
            stop = null;
            Draw();
            Host.Relayout(this);
        }
    }

    private bool CanvasExists => File.Exists(TasteFiles.Canvas(Session));

    private void Restore()
    {
        var source = TasteSources.FromKey(Session.Options.GetValueOrDefault("source")) ?? TasteSource.Url;
        row.Source = source;
        row.Rounds = Session.Rounds;
        string? address = Session.Options.GetValueOrDefault("address");
        if (source == TasteSource.Url) row.Address.Text = address ?? "";
        else row.SetFile(Session.Inputs.FirstOrDefault());
        row.Lock(true);
    }

    private void OnSourceChanged()
    {
        if (row.Source != TasteSource.Url) drop.SetKind(row.Source);
        row.SetFile(drop.Selected);
        Draw();
        UpdateReady();
    }

    private void OnProgress(TasteProgress p)
    {
        progress = p;
        Draw();
    }

    /// 시작 can be pressed once the input is there and a browser is to measure and check with.
    private void UpdateReady()
    {
        bool input = row.Source == TasteSource.Url ? row.Address.Address is not null : drop.Selected is not null;
        row.SetCanStart(input && HeadlessBrowser.Available);
        Draw();
    }

    private void Begin()
    {
        if (Started || running) return;
        var source = row.Source;
        string? input = source == TasteSource.Url ? row.Address.Address : drop.Selected;
        if (input is null || !HeadlessBrowser.Available) return;
        Session.Rounds = row.Rounds;
        row.Lock(true);
        drop.Lock(true);
        _ = Run(source, input);
    }

    /// Starts the same input over in this session (a failed or stopped run, or one the user wants again).
    private void Again()
    {
        if (running || !Started) return;
        var source = TasteSources.FromKey(Session.Options.GetValueOrDefault("source")) ?? TasteSource.Url;
        string? input = source == TasteSource.Url ? Session.Options.GetValueOrDefault("address") : Session.Inputs.Select(i => Path.Combine(Session.Folder, i)).FirstOrDefault();
        if (input is null) return;
        _ = Run(source, input);
    }

    private async Task Run(TasteSource source, string input)
    {
        using var linked = new CancellationTokenSource();
        stop = linked;
        running = true;
        working.Show(source == TasteSource.Picture ? PictureFiles.Load(input, ThumbDecodeWidth) : null, DateTime.Now);
        Host.Relayout(this);
        try
        {
            await runner.Run(source, input, linked.Token);
        }
        finally
        {
            running = false;
            Host.Saved(Session); // the runner's last save came while still busy: a screen left off-screen is let go now
            working.Rest();
            stop = null;
            Draw();
            Host.Relayout(this);
        }
    }

    /// Everything the screen shows, from the session and the run's progress.
    private void Draw()
    {
        stages.Show(progress, Session.Status == LabStatus.Stopped);
        body.Children.Clear();
        SetHint();
        if (!Started)
        {
            if (row.Source != TasteSource.Url)
            {
                drop.MaxWidth = DropMaxWidth;
                body.Children.Add(drop);
            }
            return;
        }
        if (running) body.Children.Add(working);
        else if (CanvasExists) body.Children.Add(new TasteResultView(runner.Summary, Preview(), Copy, OpenCanvas));
    }

    /// The picture a run works on, for the working panel: the input image (an address or a video shows none).
    private BitmapSource? InputPicture() =>
        TasteSources.FromKey(Session.Options.GetValueOrDefault("source")) == TasteSource.Picture && Session.Inputs.FirstOrDefault() is { } rel
            ? PictureFiles.Load(Path.Combine(Session.Folder, rel), ThumbDecodeWidth)
            : null;

    private string? Preview() => File.Exists(TasteFiles.Preview(Session)) ? TasteFiles.Preview(Session) : null;

    private void SetHint()
    {
        string text = "";
        var ink = Theme.P.TextFaint;
        if (!Started)
        {
            if (!HeadlessBrowser.Available)
            {
                text = Tr("Edge, Chrome, Brave 같은 Chromium 브라우저가 필요합니다. 설치한 뒤 다시 여세요.", "A Chromium browser (Edge, Chrome or Brave) is needed. Install one and open this again.");
                ink = Theme.P.Danger;
            }
            else if (!row.CanStart)
            {
                text = row.Source switch
                {
                    TasteSource.Url => Tr("시작하려면 주소를 입력하세요", "Enter an address to start"),
                    TasteSource.Picture => Tr("시작하려면 이미지를 넣으세요", "Add a picture to start"),
                    _ => Tr("시작하려면 영상을 넣으세요", "Add a video to start"),
                };
            }
        }
        else if (running) text = Tr("AI가 쓰고 고치는 데 몇 분 걸릴 수 있습니다", "The AI may take a few minutes to write and fix");
        else if (Session.Status == LabStatus.Failed)
        {
            text = Session.Error ?? "";
            ink = Theme.P.Danger;
        }
        else if (Session.Status == LabStatus.Stopped) text = Tr("정지됨. 다시 하기를 누르면 처음부터 다시 시작합니다.", "Stopped. Run again starts over.");
        hint.Text = text;
        hint.Foreground = ink;
        hint.Visibility = text.Length == 0 ? Visibility.Hidden : Visibility.Visible; // the line keeps its room: nothing below it jumps
    }

    private void Copy(string hex) => Host.Toast(Launch.Copied(Launch.Copy(hex), Tr($"{hex} 복사 완료", $"Copied {hex}")));

    private void OpenCanvas() => Host.Open(TasteFiles.Canvas(Session));
}
