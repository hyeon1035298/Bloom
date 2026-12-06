using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// 그림에서 프롬프트's result in two columns: on the left the reference (with the 10 % grid on a switch) and its colours,
/// on the right the prompts as one line or as layers, 이 프롬프트로 그리기 and the pictures drawn. While the AI is still
/// writing, or when it failed, the right side says so in place of the prompts; the left side is measured on this PC and
/// is there from the start.
internal sealed class ImagePromptResultPane : Grid
{
    private const double LeftMax = 780, RightMax = 800, RightMin = 420, Gap = 44, PadTop = 22, PadSide = 32, HeaderHeight = 28, HeaderGap = 10;

    /// What the left column needs besides the picture: its header and the colour band with a row or two of chips.
    private const double BelowPicture = 124;

    private const string LineTab = "line", LayersTab = "layers", ChatGpt = "chatgpt", Claude = "claude";

    private readonly LabSession session;
    private readonly ILabHost host;
    private readonly ReferencePicture picture;
    private readonly ContentControl band = new();
    private readonly Grid columns = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly StackPanel prompts = new();
    private readonly StackPanel drawn = new();
    private readonly WrapPanel pictures = new();
    private readonly Segmented tabs;
    private readonly PromptGhostButton copyAll;
    private readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly List<PromptLayerCard> cards = new();
    private ImagePromptDoc? doc;
    private DateTime since;
    private string tab = LayersTab;
    private string engine = CodexAvailable ? ChatGpt : Claude;
    private string? drawingText;
    private TextBlock? elapsed;
    private TextBlock? drawElapsed;
    private string? drawError, failure;
    private long drawSince;

    public ImagePromptResultPane(LabSession session, ILabHost host, string reference, IReadOnlyList<PaletteShare> palette)
    {
        this.session = session;
        this.host = host;
        picture = new ReferencePicture(reference);
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LeftMax) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(RightMax) });
        columns.Margin = new Thickness(PadSide, PadTop, PadSide, 6);
        Children.Add(columns);

        // left: header, picture, colours
        var left = new StackPanel { Margin = new Thickness(0, 0, Gap, 0) };
        var head = new Grid { Height = HeaderHeight, Margin = new Thickness(0, 0, 0, HeaderGap) };
        head.Children.Add(Theme.T(Tr("레퍼런스", "Reference"), 12, Theme.P.TextDim, Theme.Medium, false));
        var gridRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var gridLabel = Theme.T(Tr("격자 10%", "Grid 10%"), 12, Theme.P.TextDim, Theme.Regular, false);
        gridLabel.Margin = new Thickness(0, 0, 9, 0);
        var gridSwitch = new Switch(false);
        gridSwitch.Cursor = Cursors.Hand;
        gridSwitch.MouseLeftButtonUp += (_, e) =>
        {
            gridSwitch.On = !gridSwitch.On;
            picture.Grid = gridSwitch.On;
            e.Handled = true;
        };
        gridSwitch.ToolTip = Tr("10% 간격 격자", "A grid with lines every 10%");
        gridRow.Children.Add(gridLabel);
        gridRow.Children.Add(gridSwitch);
        head.Children.Add(gridRow);
        left.Children.Add(head);
        picture.HorizontalAlignment = HorizontalAlignment.Left;
        picture.VerticalAlignment = VerticalAlignment.Top;
        left.Children.Add(picture);
        band.Margin = new Thickness(0, 16, 0, 0);
        left.Children.Add(band);
        SetPalette(palette);
        columns.Children.Add(left);

        // right: tabs, then what scrolls
        tabs = new Segmented(new[] { (LineTab, Tr("한 줄", "One line")), (LayersTab, Tr("레이어", "Layers")) }, tab);
        tabs.Picked += v =>
        {
            tab = v;
            PaintPrompts();
        };
        copyAll = new PromptGhostButton(G.Copy, Tr("모두 복사", "Copy all"), () =>
        {
            if (doc is null) return;
            Copy(doc.TextOf(tab == LayersTab));
            copyAll!.Flash(Tr("복사됨", "Copied"));
        });
        var tabRow = new Grid { Height = HeaderHeight, Margin = new Thickness(0, 0, 0, HeaderGap), VerticalAlignment = VerticalAlignment.Top };
        tabs.HorizontalAlignment = HorizontalAlignment.Left;
        copyAll.HorizontalAlignment = HorizontalAlignment.Right;
        tabRow.Children.Add(tabs);
        tabRow.Children.Add(copyAll);
        var content = new StackPanel { Margin = new Thickness(0, 0, 10, 12) };
        content.Children.Add(prompts);
        content.Children.Add(drawn);
        var scroller = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Template = Launcher.ThinScroll(), Focusable = false };
        var right = new Grid();
        right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(scroller, 1);
        right.Children.Add(tabRow);
        right.Children.Add(scroller);
        Grid.SetColumn(right, 1);
        columns.Children.Add(right);

        clock.Tick += (_, _) => Tick();
        Unloaded += (_, _) => clock.Stop();
        SizeChanged += (_, _) => Fit();
        BuildDraw();
        PaintPrompts();
    }

    /// The user asked to draw with `engine` ("chatgpt" | "claude").
    public event Action<string>? DrawRequested;

    /// 다시 시도 on the failure card.
    public event Action? RetryRequested;

    /// The layered form is the one on show (else the one line).
    public bool LayersShown => tab == LayersTab;

    /// Copies `text` to the clipboard and says so when it could not.
    public Action<string> Copy => text =>
    {
        if (!Launch.Copy(text)) host.Toast(Launch.Copied(false, ""));
    };

    private static bool CodexAvailable => ImagePromptDrawer.WhyNot(ChatGpt) is null;

    public void SetPalette(IReadOnlyList<PaletteShare> palette) =>
        band.Content = palette.Count > 0 ? new ColorBand(palette, Copy) : null;

    /// The AI is writing the prompts.
    public void ShowRunning(DateTime startedAt)
    {
        doc = null;
        since = startedAt;
        failure = null;
        PaintPrompts();
    }

    /// The AI failed or was stopped: `message` and a way to try again.
    public void ShowFailure(string message)
    {
        doc = null;
        failure = message;
        PaintPrompts();
    }

    /// The prompts are in (or were revised): the cards show them.
    public void ShowDoc(ImagePromptDoc next)
    {
        doc = next;
        failure = null;
        if (next.Palette.Count > 0) SetPalette(next.Palette);
        PaintPrompts();
    }

    /// A picture was drawn: it joins the others.
    public void AddPicture(LabResult result) => pictures.Children.Add(Picture(result));

    /// Drawing is on (`text` says what, with the time under it) or over (null); `error` says why a run ended early.
    public void SetDrawing(string? text, string? error = null)
    {
        bool wasDrawing = drawingText is not null;
        drawingText = text;
        drawError = error;
        if (text is not null && !wasDrawing) drawSince = Environment.TickCount64;
        BuildDraw();
    }

    /// Left column as wide as the picture can be and the right one what is left, the pair centred.
    private void Fit()
    {
        double h = Math.Max(160, ActualHeight - PadTop - HeaderHeight - HeaderGap - BelowPicture), w = ActualWidth - 2 * PadSide;
        double left = Math.Clamp(h * picture.Aspect, 160, LeftMax);
        left = Math.Min(left, Math.Max(160, w - Gap - RightMin));
        picture.MaxHeight = h;
        double right = Math.Clamp(w - left - Gap, RightMin, RightMax);
        columns.ColumnDefinitions[0].Width = new GridLength(left + Gap);
        columns.ColumnDefinitions[1].Width = new GridLength(right);
    }

    private void Tick()
    {
        if (elapsed is not null) elapsed.Text = Clock((DateTime.Now - since).TotalSeconds);
        if (drawElapsed is not null) drawElapsed.Text = Clock((Environment.TickCount64 - drawSince) / 1000.0);
        if (elapsed is null && drawElapsed is null) clock.Stop();
    }

    private static string Clock(double seconds) => $"{(int)seconds / 60}:{(int)seconds % 60:00}";

    private void PaintPrompts()
    {
        prompts.Children.Clear();
        elapsed = null;
        tabs.IsEnabled = copyAll.IsEnabled = doc is not null;
        tabs.Opacity = copyAll.Opacity = doc is null ? 0.45 : 1;
        drawn.Visibility = doc is null ? Visibility.Collapsed : Visibility.Visible;
        if (doc is null)
        {
            prompts.Children.Add(failure is null ? Working() : Failed(failure));
            return;
        }
        if (tab == LineTab)
        {
            cards.Clear();
            prompts.Children.Add(OneLineCard(doc.OneLine));
            return;
        }
        if (cards.Count == doc.Layers.Count)
            for (int i = 0; i < cards.Count; i++) cards[i].Set(doc.Layers[i]);
        else
        {
            cards.Clear();
            cards.AddRange(doc.Layers.Select(l => new PromptLayerCard(l, Copy) { Margin = new Thickness(0, 0, 0, 6) }));
        }
        foreach (var card in cards) prompts.Children.Add(card);
    }

    private SmoothBorder OneLineCard(string text)
    {
        var body = Theme.T(text, 13, Theme.P.Text, Theme.Regular, false);
        body.TextWrapping = TextWrapping.Wrap;
        body.VerticalAlignment = VerticalAlignment.Top;
        body.Margin = new Thickness(6, 4, 8, 4);
        PromptGhostButton? copy = null;
        copy = new PromptGhostButton(G.Copy, Tr("복사", "Copy"), () =>
        {
            Copy(text);
            copy!.Flash(Tr("복사됨", "Copied"));
        });
        copy.VerticalAlignment = VerticalAlignment.Top;
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(copy, 1);
        row.Children.Add(body);
        row.Children.Add(copy);
        return new SmoothBorder { Role = () => Radii.Card(12), Background = Theme.P.Card, Padding = new Thickness(10, 8, 6, 10), Child = row };
    }

    /// The AI is at work: a line and the time it has taken.
    private SmoothBorder Working()
    {
        elapsed = Theme.T(Clock((DateTime.Now - since).TotalSeconds), 12, Theme.P.TextFaint, Theme.Regular, false);
        elapsed.Margin = new Thickness(10, 0, 0, 0);
        clock.Start();
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(Theme.Sparkle(13, Theme.P.Accent));
        var text = Theme.T(Tr("AI가 프롬프트를 쓰는 중", "The AI is writing the prompts"), 13, Theme.P.Text, Theme.Regular, false);
        text.Margin = new Thickness(9, 0, 0, 0);
        row.Children.Add(text);
        row.Children.Add(elapsed);
        return new SmoothBorder { Role = () => Radii.Card(12), Background = Theme.P.Card, Padding = new Thickness(14, 14, 14, 15), Child = row };
    }

    private SmoothBorder Failed(string message)
    {
        var col = new StackPanel();
        var text = Theme.T(message, 13, Theme.P.Text, Theme.Regular, false);
        text.TextWrapping = TextWrapping.Wrap;
        col.Children.Add(text);
        var retry = ActionButton.Make(Tr("다시 시도", "Try again"), false, () => RetryRequested?.Invoke());
        retry.Margin = new Thickness(0, 12, 0, 0);
        retry.Height = 28;
        retry.HorizontalAlignment = HorizontalAlignment.Left;
        col.Children.Add(retry);
        return new SmoothBorder { Role = () => Radii.Card(12), Background = Theme.P.Card, Padding = new Thickness(14, 13, 14, 14), Child = col };
    }

    /// 이 프롬프트로 그리기: the engine, 그리기, why it can't, and the pictures so far.
    private void BuildDraw()
    {
        drawn.Children.Clear();
        drawElapsed = null;
        var row = new Grid { Margin = new Thickness(0, 14, 0, 0), Height = 36 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(Theme.T(Tr("이 프롬프트로 그리기", "Draw from this prompt"), 12.5, Theme.P.Text, Theme.Semi, false));
        var pick = new Segmented(new[] { (ChatGpt, "ChatGPT"), (Claude, "Claude") }, engine) { Margin = new Thickness(0, 0, 8, 0) };
        pick.Picked += v =>
        {
            engine = v;
            BuildDraw();
        };
        Grid.SetColumn(pick, 1);
        row.Children.Add(pick);
        string? why = ImagePromptDrawer.WhyNot(engine);
        bool busy = drawingText is not null;
        var go = ActionButton.Make(Tr("그리기", "Draw"), true, () =>
        {
            if (why is null && !busy) DrawRequested?.Invoke(engine);
        });
        go.Margin = new Thickness(0);
        go.Height = 30;
        go.Opacity = why is null && !busy ? 1 : 0.45;
        go.Cursor = why is null && !busy ? Cursors.Hand : Cursors.Arrow;
        Grid.SetColumn(go, 2);
        row.Children.Add(go);
        drawn.Children.Add(row);
        if (why is not null) drawn.Children.Add(Note(why, Theme.P.TextFaint));
        if (drawError is not null) drawn.Children.Add(Note(drawError, Theme.P.Danger));
        if (drawingText is not null) drawn.Children.Add(DrawWait(drawingText));
        pictures.Margin = new Thickness(0, 12, 0, 0);
        drawn.Children.Add(pictures);
    }

    private static TextBlock Note(string text, Brush ink)
    {
        var t = Theme.T(text, 11.5, ink, Theme.Regular, false);
        t.TextWrapping = TextWrapping.Wrap;
        t.Margin = new Thickness(0, 4, 0, 0);
        return t;
    }

    private FrameworkElement DrawWait(string text)
    {
        clock.Start();
        drawElapsed = Theme.T(Clock((Environment.TickCount64 - drawSince) / 1000.0), 12, Theme.P.TextFaint, Theme.Regular, false);
        drawElapsed.Margin = new Thickness(10, 0, 0, 0);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        row.Children.Add(Theme.Sparkle(12, Theme.P.Accent));
        var t = Theme.T(text, 12, Theme.P.TextDim, Theme.Regular, false);
        t.Margin = new Thickness(8, 0, 0, 0);
        row.Children.Add(t);
        row.Children.Add(drawElapsed);
        return row;
    }

    private FrameworkElement Picture(LabResult result) => new DrawnPictureCard(session, result, host) { Margin = new Thickness(0, 0, 16, 14) };

    /// The pictures drawn before, in the order they were made (a reopened session).
    public void ShowPictures(IEnumerable<LabResult> results)
    {
        pictures.Children.Clear();
        foreach (var r in results) AddPicture(r);
    }
}
