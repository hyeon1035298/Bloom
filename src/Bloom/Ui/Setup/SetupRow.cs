using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Ai;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// One AI tool as it stands on this PC (AiSetup): what it is for, where it comes from and how large it is, how far its
/// installation is, and the one step that is next. The first setup, the settings and an empty chat show the same row. As
/// tall in every state, so a list of them does not move while tools arrive.
internal sealed class SetupRow : SmoothBorder
{
    private const double Seat = 36, BriefSeat = 24, SeatGap = 12, EndGap = 14, NameLine = 20, TextLine = 18, FootLine = 17, GaugeHeight = 8, BriefLine = 32, ShareWide = 32;

    private readonly Host host;
    private readonly AiSetup setup;
    private readonly string kind;
    private readonly SetupPlace place;
    private SetupTool? shown;
    private TickBox? box;
    private FrameworkElement? step; // the button of the state shown, and what it does
    private Action? act;
    private GaugeBar? gauge;
    private TextBlock? share;
    private bool ticked, hover;

    public SetupRow(Host host, AiSetup setup, string kind, SetupPlace place = SetupPlace.Card)
    {
        (this.host, this.setup, this.kind, this.place) = (host, setup, kind, place);
        CornerRadius = Radii.Raised;
        Padding = place switch
        {
            SetupPlace.Line => default,
            SetupPlace.Brief => new Thickness(12, 5, 10, 5),
            _ => new Thickness(12, 9, 14, 9),
        };
        BorderThickness = new Thickness(place == SetupPlace.Line ? 0 : 1);
        Background = place switch
        {
            SetupPlace.Line => Brushes.Transparent,
            SetupPlace.Card => Theme.P.Pane, // it lies on a chat, which may be on a card itself
            _ => Theme.P.Card,
        };
        if (place == SetupPlace.List)
        {
            TutorialParts.TabStop(this, Radii.Grown(CornerRadius, 2));
            TutorialParts.Keys(this, Turn);
        }
        MouseEnter += (_, _) => Hover(true);
        MouseLeave += (_, _) => Hover(false);
        MouseLeftButtonUp += (_, e) =>
        {
            if (box is null) return;
            Turn();
            e.Handled = true;
        };
        Show(setup[kind]);
        Loaded += (_, _) =>
        {
            setup.Changed -= Changed;
            setup.Changed += Changed;
            host.SetupRows.Add(this);
            Show(setup[kind]); // what changed while it was off the screen
        };
        Unloaded += (_, _) =>
        {
            setup.Changed -= Changed;
            host.SetupRows.Remove(this);
        };
    }

    /// The row of `tool` that the user can see now.
    public bool InView(string tool) => tool == kind && IsVisible && Window.GetWindow(this) is { IsActive: true };

    /// The user ticked it or took the tick away.
    public event Action<bool>? Ticked;

    public bool On
    {
        get => ticked;
        set
        {
            ticked = value;
            if (box is not null) box.On = value;
        }
    }

    /// What the button of the state shown does.
    public void Act() => act?.Invoke();

    private void Turn()
    {
        if (box is null) return;
        On = !ticked;
        InvokeBorder.Toggled(this, ticked);
        Ticked?.Invoke(ticked);
    }

    /// A row that is ticked is that box for a screen reader.
    protected override AutomationPeer? OnCreateAutomationPeer() =>
        place == SetupPlace.List ? new InvokeBorder.Peer(this, Turn, () => ticked) : base.OnCreateAutomationPeer();

    private void Changed(SetupTool row)
    {
        if (row.Kind == kind) Show(row);
    }

    private void Show(SetupTool row)
    {
        if (row == shown) return;
        // looked for once more: what is known of it stays until there is an answer
        if (row.State == SetupState.Looking && shown is { Busy: false }) return;
        // a percent more moves the ruler alone
        if (gauge is not null && row.Progress is { } done && shown is { Progress: not null } was && was with { Progress = done } == row)
        {
            shown = row;
            Measured(done);
            return;
        }
        bool held = IsKeyboardFocusWithin;
        var before = shown;
        shown = row;
        (box, step, act, gauge, share) = (null, null, null, null, null);
        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bool brief = place == SetupPlace.Brief;
        var mark = AiMark.Tile(kind, brief ? BriefSeat : Seat);
        mark.Margin = new Thickness(0, 0, SeatGap, 0);
        line.Children.Add(mark);
        var words = brief ? BriefWords(row) : Words(row);
        Grid.SetColumn(words, 1);
        line.Children.Add(words);
        if (End(row) is { } end)
        {
            end.VerticalAlignment = VerticalAlignment.Center;
            end.Margin = new Thickness(EndGap, 0, 0, 0);
            Grid.SetColumn(end, 2);
            line.Children.Add(end);
        }
        line.Height = brief ? BriefLine : NameLine + TextLine + FootLine;
        Child = line;
        Focusable = box is not null;
        string said = $"{row.Name}, {State(row).Item1}";
        AutomationProperties.SetName(this, said);
        if (before is not null && before.State != row.State) Announcements.Say(this, said, "setup");
        Draw();
        if (!held) return;
        // the button that had the keyboard is gone with its state: the next one takes it, else the window
        UpdateLayout();
        var next = step ?? (Focusable ? this : null);
        if (next is null || !next.Focus()) Window.GetWindow(this)?.Focus();
    }

    // ── the words ───────────────────────────────────────────────────────────────────────────────
    private FrameworkElement Words(SetupTool row)
    {
        var all = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        all.Children.Add(NameAndState(row));
        if (row.State is SetupState.Failed or SetupState.NeedsSignIn or SetupState.SigningIn && row.Step.Length == 0)
        {
            // what happened and what to do takes both lines
            all.Children.Add(new TutorialParts.EvenLines(Theme.T(Hangul.KeepAll(row.Message), TextSize.Small, Theme.P.TextDim), (TextLine + FootLine) / 2, 2));
            return all;
        }
        if (Gauge(row) is { } under)
        {
            var now = new Grid();
            now.Children.Add(TutorialParts.Lines(Theme.T(row.Message, TextSize.Small, Theme.P.TextDim), TextLine));
            if (share is not null) now.Children.Add(share);
            all.Children.Add(now);
            under.VerticalAlignment = VerticalAlignment.Center;
            all.Children.Add(new Grid { Height = FootLine, Children = { under } });
            return all;
        }
        all.Children.Add(TutorialParts.Lines(Theme.T(Use(kind), TextSize.Small, Theme.P.TextDim), TextLine));
        if (Detail(row) is { Length: > 0 } detail) all.Children.Add(TutorialParts.Lines(Theme.T(detail, TextSize.Small, Theme.P.TextFaint), FootLine));
        return all;
    }

    private static StackPanel NameAndState(SetupTool row)
    {
        var name = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        name.Children.Add(TutorialParts.Lines(Theme.T(row.Name, TextSize.Row, Theme.P.Text, Theme.Semi), NameLine));
        var (state, ink) = State(row);
        var said = TutorialParts.Lines(Theme.T(state, TextSize.Small, ink), NameLine);
        said.Margin = new Thickness(8, 0, 0, 0);
        name.Children.Add(said);
        return name;
    }

    /// The name and the state alone, with an installation's ruler after them on the same line; what else there is to say is in
    /// a tooltip.
    private FrameworkElement BriefWords(SetupTool row)
    {
        var name = NameAndState(row);
        if (row.State is SetupState.Failed or SetupState.NeedsSignIn) name.ToolTip = row.Message;
        if (Gauge(row) is not { } under) return name;
        var all = new DockPanel();
        all.Children.Add(name);
        if (share is not null)
        {
            // as wide from one digit to three, so the ruler keeps its length
            share.MinWidth = ShareWide;
            share.TextAlignment = TextAlignment.Right;
            DockPanel.SetDock(share, Dock.Right);
            all.Children.Add(share);
        }
        under.VerticalAlignment = VerticalAlignment.Center;
        under.Margin = new Thickness(SeatGap, 0, share is null ? 0 : EndGap / 2, 0);
        all.Children.Add(under);
        return all;
    }

    /// An installation's ruler, or the running line where its length is not known; null for any other state.
    private FrameworkElement? Gauge(SetupTool row)
    {
        if (row.State != SetupState.Installing) return null;
        if (row.Progress is not { } done) return new WorkLine { Working = true, Height = GaugeHeight };
        gauge = new GaugeBar(GaugeHeight);
        Share();
        Measured(done);
        return gauge;
    }

    private TextBlock Share()
    {
        if (share is not null) return share;
        share = TutorialParts.Lines(Theme.T("", TextSize.Small, Theme.P.Text), TextLine);
        share.HorizontalAlignment = HorizontalAlignment.Right;
        share.VerticalAlignment = VerticalAlignment.Center;
        return share;
    }

    private void Measured(double done)
    {
        gauge!.Share = done;
        share!.Text = $"{(int)Math.Round(done * 100)}%";
    }

    /// The state in a word or two, and its ink: a word only for what is well or needs the user.
    private static (string, Brush) State(SetupTool row) => row.State switch
    {
        SetupState.Installing => (Tr("설치 중", "Installing"), Theme.P.TextFaint),
        _ when row.Step.Length > 0 => (row.Step, Theme.P.TextFaint),
        SetupState.Looking => (Tr("확인 중", "Checking"), Theme.P.TextFaint),
        SetupState.Installed => (Tr("설치됨", "Installed"), Theme.P.Ok),
        SetupState.NeedsSignIn => (Tr("로그인 필요", "Sign-in required"), Theme.P.Warn),
        SetupState.SigningIn => (Tr("로그인 중", "Signing in"), Theme.P.TextFaint),
        SetupState.Ready => (Tr("사용 가능", "Ready"), Theme.P.Ok),
        SetupState.Failed => (row.Path is null ? Tr("설치 실패", "Installation failed") : Tr("확인 실패", "Check failed"), Theme.P.Warn),
        SetupState.Cancelled => (Tr("취소됨", "Cancelled"), Theme.P.TextFaint),
        _ => (Tr("설치 안 됨", "Not installed"), Theme.P.TextFaint),
    };

    /// What a tool is good for in Bloom, in a line.
    public static string Use(string kind) => kind switch
    {
        "claude" => Tr("AI 채팅과 번역, 코드 작업 알림", "AI chat, translation and coding task notices"),
        "chatgpt" => Tr("AI 채팅과 번역, 이미지 생성", "AI chat, translation and image creation"),
        _ => Tr("여러 회사 모델을 골라 쓰는 AI 채팅과 번역", "AI chat and translation with models from many companies"),
    };

    /// The faint line: of a tool that is here its version and account, of one that is not where it comes from and how much.
    private static string Detail(SetupTool row)
    {
        if (row.Path is null)
            return row.State == SetupState.Looking ? "" : Tr($"{row.Source}에서 약 {Megabytes(row.EstimatedDownloadBytes)} MB", $"About {Megabytes(row.EstimatedDownloadBytes)} MB from {row.Source}");
        string? version = row.Version is { } v ? Tr($"버전 {v}", $"Version {v}") : null;
        // recording mode: no address
        string? account = row.State == SetupState.Ready && !Demo.On && row.AccountId is { } id && AiAccounts.Find(id) is { } a ? AiAccounts.Label(a) : null;
        return account is null ? version ?? "" : version is null ? account : $"{account}, {version}";
    }

    /// A download's size as known before it starts, to ten megabytes: it is an estimate.
    public static long Megabytes(long bytes) => (long)Math.Round(bytes / 1024.0 / 1024 / 10) * 10;

    // ── the next step ───────────────────────────────────────────────────────────────────────────
    private FrameworkElement? End(SetupTool row)
    {
        if (row.Busy) return row.State == SetupState.Looking ? null : Button(row.ActionText, () => setup.Cancel(kind));
        switch (row.State)
        {
            case SetupState.Missing when place == SetupPlace.List:
                return box = new TickBox(ticked);
            case SetupState.Missing:
                return Button(row.ActionText, () => _ = setup.StartAsync(kind));
            case SetupState.Ready when host.OffersChat(row):
                return Button(Host.UseForChatText, () =>
                {
                    host.UseForChat(row);
                    shown = null; // the offer is taken
                    Show(row);
                });
            case SetupState.Ready when place != SetupPlace.Line:
                return null;
            case SetupState.Ready:
            case SetupState.Installed:
                // A file alone does not prove sign-in. A session can also expire, so Settings keeps a way to check again.
                act = () => _ = setup.StartAsync(kind);
                return step = TutorialParts.Link(row.State == SetupState.Ready ? row.ActionText : Tr("로그인 확인", "Check sign-in"), act, 12.5, Theme.P.TextDim);
            case SetupState.Failed when row.Error == SetupError.System:
                return Button(row.GuideText, () => Launch.Open(row.Guide)); // trying again would end the same
            case SetupState.Failed:
                var again = Button(row.ActionText, () => _ = setup.RetryAsync(kind));
                var (words, target) = row.Error == SetupError.Integrity ? (row.GuideText, row.Guide) : (row.LogText, row.LogPath);
                if (target is null || place == SetupPlace.Brief) return again;
                var both = new StackPanel();
                again.HorizontalAlignment = HorizontalAlignment.Right;
                both.Children.Add(again);
                var link = TutorialParts.Link(words, () => Launch.Open(target), 12, Theme.P.TextDim);
                link.HorizontalAlignment = HorizontalAlignment.Right;
                link.Margin = new Thickness(0, 5, 0, 0);
                both.Children.Add(link);
                return both;
            default:
                return Button(row.ActionText, () => _ = setup.ActAsync(kind));
        }
    }

    private SmoothBorder Button(string label, Action click)
    {
        var b = ActionButton.Make(label, false, click);
        b.Margin = default;
        TutorialParts.Focusable(b, click, Radii.Grown(b.CornerRadius, 2), enter: true);
        (step, act) = (b, click);
        return b;
    }

    // ── the look ────────────────────────────────────────────────────────────────────────────────
    private void Hover(bool over)
    {
        hover = over;
        Draw();
    }

    private void Draw()
    {
        bool takes = box is not null;
        BorderBrush = hover && takes ? Theme.P.EdgeStrong : Theme.P.CardLine;
        Cursor = takes ? Cursors.Hand : null;
    }
}
