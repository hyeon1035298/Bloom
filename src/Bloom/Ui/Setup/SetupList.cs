using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Bloom.App;
using Bloom.Core;

namespace Bloom.Ui;

/// The AI tools one under the other, the missing ones to tick, and under them how much comes down and the one button that
/// installs what is ticked. Nothing starts before that button is pressed. What is ticked is the caller's set, so it
/// outlives the list.
internal sealed class SetupList : StackPanel
{
    private const double Gap = 6, FootGap = 12, Between = 16;

    private readonly AiSetup setup;
    private readonly HashSet<string> ticked;
    private readonly Grid foot = new() { Margin = new Thickness(0, FootGap, 0, 0) };
    private readonly TutorialParts.EvenLines words;
    private SmoothBorder? install;

    public SetupList(Host host, AiSetup setup, HashSet<string> ticked)
    {
        (this.setup, this.ticked) = (setup, ticked);
        foreach (var tool in setup.Tools)
        {
            string kind = tool.Kind;
            var row = new SetupRow(host, setup, kind, SetupPlace.List) { On = ticked.Contains(kind), Margin = new Thickness(0, Children.Count == 0 ? 0 : Gap, 0, 0) };
            row.Ticked += on =>
            {
                if (on) ticked.Add(kind);
                else ticked.Remove(kind);
                Follow();
                Ticked?.Invoke();
            };
            Children.Add(row);
        }
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        words = new TutorialParts.EvenLines(Theme.T("", 12, Theme.P.TextFaint), 17, 2) { VerticalAlignment = VerticalAlignment.Center };
        foot.Children.Add(words);
        Children.Add(foot);
        Follow();
        Loaded += (_, _) =>
        {
            setup.Changed -= Changed;
            setup.Changed += Changed;
            Follow();
        };
        Unloaded += (_, _) => setup.Changed -= Changed;
    }

    /// The user ticked a tool or took a tick away.
    public event Action? Ticked;

    /// The button was pressed: the installations are on their way.
    public event Action? Started;

    /// The tools of `kinds` that would be installed: ticked, and not on this PC.
    public static List<SetupTool> Waiting(AiSetup setup, IReadOnlySet<string> kinds) =>
        [.. setup.Tools.Where(t => t.State == SetupState.Missing && kinds.Contains(t.Kind))];

    public static void Start(AiSetup setup, IReadOnlySet<string> kinds)
    {
        foreach (var tool in Waiting(setup, kinds)) _ = setup.StartAsync(tool.Kind);
    }

    private void Changed(SetupTool row)
    {
        if (row.Progress is null && row.State != SetupState.Looking) Follow();
    }

    private void Install()
    {
        if (Waiting(setup, ticked).Count == 0) return;
        Start(setup, ticked);
        Follow();
        Started?.Invoke();
    }

    /// The line under the rows: what the button would do, else that the window need not wait for what is running.
    private void Follow()
    {
        var waiting = Waiting(setup, ticked);
        bool missing = setup.Tools.Any(t => t.State == SetupState.Missing);
        bool running = setup.Tools.Any(t => t.State == SetupState.Installing || t.Busy && ticked.Contains(t.Kind));
        foot.Visibility = missing || running ? Visibility.Visible : Visibility.Collapsed;
        Button(waiting.Count > 0, shown: missing && (!running || waiting.Count > 0));
        long size = SetupRow.Megabytes(waiting.Sum(t => t.EstimatedDownloadBytes));
        words.Text.Text = Hangul.KeepAll(waiting.Count > 0
            ? Tr($"약 {size} MB를 받습니다.", $"Downloads about {size} MB.") + " " + waiting[0].InstallNotice
            : running ? Tr("설치하는 동안 다음으로 넘어가거나 창을 닫아도 됩니다.", "You can go on or close this window while it installs.")
            : Tr("사용할 도구를 고르세요. 나중에 설정에서도 설치할 수 있습니다.", "Choose the tools to use. You can also install them later in Settings."));
        words.InvalidateMeasure();
    }

    /// The button: the window's main step while something is ticked, else a plain one that cannot be pressed.
    private void Button(bool lead, bool shown)
    {
        if (install is not null && install.IsEnabled != lead)
        {
            foot.Children.Remove(install);
            install = null;
        }
        if (install is null)
        {
            install = ActionButton.Step(Tr("선택한 도구 설치", "Install Selected"), Install, lead ? ButtonTone.Accent : ButtonTone.Plain);
            install.Margin = new Thickness(Between, 0, 0, 0);
            install.VerticalAlignment = VerticalAlignment.Center;
            install.IsEnabled = lead;
            install.Opacity = lead ? 1 : ButtonLook.Unusable;
            TutorialParts.Focusable(install, Install, Radii.Grown(install.CornerRadius, 2), enter: true);
            Grid.SetColumn(install, 1);
            foot.Children.Add(install);
        }
        install.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
    }
}
