using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

internal sealed partial class Launcher
{
    // The same TextBox stays in its column, even while a tool opens with an IME composition.
    // The caption and field below it are a second layer behind that row, as on the home.
    private readonly Grid toolHeading = new() { Visibility = Visibility.Collapsed };
    private (Mode Mode, string Title, int Theme, bool Pin, bool Wide, bool More, bool Dock, string? Step)? toolHeadingKey;
    private bool HasToolHeading => workspaceKey?.Tool is not null;
    private double ToolFieldTop => workspaceKey?.Can == true ? RailFieldTop - PageInset : 53;
    private const double ToolFieldHeight = FieldPlate.Height, ToolFieldSide = 24, ToolLead = 31, ToolTail = 7;
    private readonly DockPanel toolHead = new() { Height = 32, VerticalAlignment = VerticalAlignment.Top, Background = Brushes.Transparent };
    private double ToolFieldLimit => Mode == Mode.Timers ? 696 : double.PositiveInfinity;

    private void LayToolHeading()
    {
        bool wide = workspaceKey?.Can == true;
        toolHead.Margin = new Thickness(BackCenter - 14, wide ? RailHeaderTop - PageInset : 8, wide ? WideBarSide : 14, 0);
        var rows = layout.RowDefinitions;
        bool line = !View(Mode).NoLine;
        rows[0].Height = new GridLength(line ? ToolFieldTop + ToolFieldHeight + 9 : ToolFieldTop);
        rows[1].Height = rows[3].Height = new GridLength(RuleHeight);
        rows[4].Height = new GridLength(FootHeight);
        if (!line) bar.Visibility = Visibility.Collapsed;
        bar.VerticalAlignment = VerticalAlignment.Top;
        bar.Margin = new Thickness(ToolFieldSide + ToolLead, ToolFieldTop, ToolFieldSide + ToolTail, 0);
        bar.Height = ToolFieldHeight;
        bar.MaxWidth = ToolFieldLimit - ToolLead - ToolTail;
        lead.Visibility = chip.Visibility = cornerPiece.Visibility = searchRule.Visibility = Visibility.Collapsed;
        lineBox.FontSize = lineHint.FontSize = 13;
        lineHint.FontWeight = Theme.Medium;
        TextOptions.SetTextFormattingMode(lineHint, TextFormattingMode.Ideal);
        body.Margin = default;
        footLine.Visibility = foot.Visibility = Visibility.Visible;
    }

    /// The one step at the end of the heading, in the bright button: a new note, the files to play, the other of the calendar
    /// and the timers. Null: what the view is for is in its list or its preview.
    private (char Glyph, string Name, Action Run)? HeadStep() => Mode switch
    {
        Mode.Timers when Features.Shows("cmd:calendar") => (G.Calendar, View(Mode.Calendar).Context(), () => Go(Mode.Calendar)),
        Mode.Calendar when Features.Shows("cmd:timer") => (G.Stopwatch, View(Mode.Timers).Context(), () => Go(Mode.Timers)),
        Mode.Notes => (G.Add, Tr("새 메모", "New note"), () => NewNote()),
        Mode.Player => (G.Search, Tr("음악 찾기", "Find music"), FindMusic),
        _ => null,
    };

    /// The way to the settings where the heading has no step, as quiet as on the home. Null: the view has nothing to set.
    private InvokeBorder? HeadSettings() => Mode switch
    {
        Mode.Calc => null,
        Mode.Keys => WorkspaceButton(G.Settings, Tr("설정", "Settings"), () => host.OpenSettings("shortcuts")),
        _ => WorkspaceButton(G.Settings, Tr("설정 (Ctrl+,)", "Settings (Ctrl+,)"), () => host.OpenSettings()),
    };

    private void UpdateToolHeading()
    {
        bool more = Selected is not null || emptyWords?.Steps is [{ Keys: "Ctrl+K" }, ..];
        bool dock = CanDockTools;
        var step = HeadStep();
        string title = Mode switch
        {
            Mode.Timers => View(Mode.Timers).Context(),
            Mode.Files => Tr("파일 검색", "Search Files"),
            Mode.Clipboard when !OnSnippets && Settings.Current.ClipHistory => Tr("클립보드 기록", "Clipboard History"),
            _ => View(Mode).Chip() ?? footContext.Text,
        };
        var key = (Mode, title, Theme.Changes, Pinned, workspaceKey?.Can == true, more, dock, step?.Name);
        if (toolHeadingKey == key) return;
        toolHeadingKey = key;
        if (toolHeading.IsKeyboardFocusWithin) FocusBox();
        toolHeading.Children.Clear();
        var p = Theme.P;
        toolHead.Children.Clear();
        toolHead.Children.Add(WorkspaceButton(G.Back, Tr("홈", "Home"), BackFromList, size: BackArrow.Size));
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(actions, Dock.Right);
        toolHead.Children.Add(actions);
        var label = Theme.Label(title, TextSize.Row, p.Text, Theme.Semi, ellipsis: true);
        label.Margin = new Thickness(4, 0, 10, 0);
        toolHead.Children.Add(label);

        var pin = WorkspaceButton(Pinned ? '\uE840' : '\uE718', Pinned ? Tr("고정 해제", "Unpin") : Tr("맨 위에 고정", "Pin to top"),
            () => SetPinned(!Pinned), selected: Pinned);
        pin.IsOn = () => Pinned;
        actions.Children.Add(pin);
        if (View(Mode).Window is not null) actions.Children.Add(WorkspaceButton(WindowGlyph, WindowTip, MoveToWindow));
        else if (dock) actions.Children.Add(DockToolsButton());
        if (more) actions.Children.Add(WorkspaceButton('\uE712', Tr("더보기", "More"), OpenActions));
        if (step is { } first)
        {
            var primary = ToolLink(first.Glyph, first.Name, first.Run);
            primary.Margin = new Thickness(8, 0, 0, 0);
            actions.Children.Add(primary);
        }
        else if (HeadSettings() is { } settings) actions.Children.Add(settings);
        toolHeading.Children.Add(toolHead);
        if (View(Mode).NoLine) return;

        var glyph = Theme.Glyph(Mode == Mode.Calc ? G.Calculator : G.Search, 13, p.TextFaint);
        glyph.Margin = new Thickness(9, 0, 0, 0);
        glyph.VerticalAlignment = VerticalAlignment.Center;
        glyph.HorizontalAlignment = HorizontalAlignment.Left;
        var field = FieldPlate.Of(new SmoothBorder
        {
            MaxWidth = ToolFieldLimit,
            Height = ToolFieldHeight,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(ToolFieldSide, ToolFieldTop, ToolFieldSide, 0),
            Child = glyph,
            IsHitTestVisible = false,
        });
        toolHeading.Children.Add(field);
    }

    private static InvokeBorder ToolLink(char icon, string name, Action run)
    {
        var p = Theme.P;
        var ink = p.ContrastTheme ? p.MainInk : p.Solid;
        var face = p.ContrastTheme ? p.Main : p.Text;
        var mark = Theme.Glyph(icon, 14, ink);
        mark.Margin = new Thickness(0, 0, 6, 0);
        var label = Theme.Label(name, 13, ink, Theme.Semi, ellipsis: true);
        var button = new InvokeBorder(run)
        {
            Background = face,
            CornerRadius = Radii.Control(28),
            Height = 28,
            MaxWidth = 202,
            Padding = new Thickness(10, 0, 10, 0),
            Cursor = System.Windows.Input.Cursors.Hand,
            Child = new DockPanel { LastChildFill = true, Children = { mark, label } },
        };
        System.Windows.Automation.AutomationProperties.SetName(button, name);
        ButtonPress.On(button, over => button.Opacity = over && !p.ContrastTheme ? .86 : 1).Click = run;
        button.TakeKeyboard();
        return button;
    }
}
