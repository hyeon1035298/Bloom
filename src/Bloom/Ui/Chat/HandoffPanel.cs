using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Core;

namespace Bloom.Ui;

/// T3에서 이어 하기 as it is seen: a card over the window with a small composer in it, what to do next (left
/// empty as well) over the folder and model chips, then 취소 and 새 스레드 만들기. A click beside the card leaves, as Esc
/// does. What the chips hold and what the main step does is the window's (ChatWindow.Handoff).
internal sealed class HandoffPanel : Grid
{
    private const double CardWidth = 470, BoxHeight = 118, MostWords = 140, ChipGap = 8;

    /// Of the free height, what is over the card: it stands high, so that a picker opened from it has room under it.
    private const double ShareAbove = 0.24;

    private readonly TextBox words;
    private readonly ChipLine chips = new() { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(-6, 8, 0, 0) };
    private readonly SmoothBorder box;
    private readonly TextBlock error = Theme.T("", TextSize.Aside, Theme.P.Warn, Theme.Regular, false);
    private readonly Border foot = new() { Margin = new Thickness(0, 16, 0, 0) };
    private readonly Action leave, start;
    private bool working;

    public HandoffPanel(Action leave, Action start)
    {
        this.leave = leave;
        this.start = start;
        Background = Brushes.Transparent; // takes the click beside the card
        MouseLeftButtonUp += (_, e) =>
        {
            if (!ReferenceEquals(e.OriginalSource, this)) return;
            e.Handled = true;
            leave();
        };

        var all = new StackPanel();
        all.Children.Add(Theme.T(Tr("T3에서 이어 하기", "Continue in T3"), 21, Theme.P.Text, Theme.Semi, false));
        var about = Theme.T(Hangul.KeepAll(Tr("이 대화를 모두 담아 T3에 새 스레드를 만듭니다. 전체 접근으로 시작합니다.", "Starts a new T3 thread with this whole chat, in full access.")), TextSize.Row, Theme.P.TextDim, Theme.Regular, false);
        all.Children.Add(new TutorialParts.EvenLines(about, 21, 3) { Margin = new Thickness(0, 7, 0, 18) });

        words = new TextBox
        {
            FontFamily = Theme.Sans,
            FontSize = 15,
            Foreground = Theme.P.Text,
            CaretBrush = Theme.P.Accent,
            SelectionBrush = Theme.P.Selection,
            SelectionOpacity = 1,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MaxHeight = MostWords,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(0),
            Template = Launcher.BareTextBox(),
        };
        string asks = Tr("이어서 할 일, 적지 않아도 됩니다", "What to do next (optional)");
        AutomationProperties.SetName(words, asks);
        var hint = Theme.T(asks, 15, Theme.P.TextFaint, Theme.Regular, false);
        hint.IsHitTestVisible = false;
        hint.VerticalAlignment = VerticalAlignment.Top;
        words.TextChanged += (_, _) => hint.Visibility = words.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var field = new Grid();
        field.Children.Add(hint);
        field.Children.Add(words);

        var composer = new DockPanel();
        DockPanel.SetDock(chips, Dock.Bottom);
        composer.Children.Add(chips);
        composer.Children.Add(field);
        box = new SmoothBorder
        {
            BorderBrush = Theme.P.Line,
            BorderThickness = new Thickness(1),
            Role = () => Radii.Raised, // inside the card's own corner
            Padding = new Thickness(18, 14, 12, 12),
            MinHeight = BoxHeight,
            Child = composer,
            Cursor = Cursors.IBeam,
        };
        box.MouseLeftButtonDown += (_, _) => words.Focus();
        all.Children.Add(box);

        error.TextWrapping = TextWrapping.Wrap;
        error.Visibility = Visibility.Collapsed;
        error.Margin = new Thickness(0, 12, 0, 0);
        all.Children.Add(error);

        Dress();
        all.Children.Add(foot);

        var card = new SmoothBorder
        {
            Width = CardWidth,
            BorderThickness = new Thickness(1),
            Role = () => Radii.Panel,
            Padding = new Thickness(24, 24, 24, 18),
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = all,
        };
        card.Look = c =>
        {
            MenuCard.Paint(c);
            c.LiftSoft(GlassLook.Window(Theme.P.Dark).Menu);
        };
        KeyboardNavigation.SetTabNavigation(card, KeyboardNavigationMode.Cycle);
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(ShareAbove, GridUnitType.Star) });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1 - ShareAbove, GridUnitType.Star) });
        SetRow(card, 1);
        Children.Add(card);
    }

    /// What was typed to do next.
    public string Words => words.Text.Trim();

    /// The box with the text and the chips: the pickers open on it.
    public FrameworkElement Box => box;

    public new void Focus() => words.Focus();

    public void SetChips(params FrameworkElement[] now)
    {
        chips.Children.Clear();
        foreach (var chip in now)
        {
            if (chips.Children.Count > 0) chip.Margin = new Thickness(ChipGap, 0, 0, 0);
            chips.Children.Add(chip);
        }
    }

    /// The main step says so while the thread is being made; `why` it was not made stands over it afterwards.
    public void Working(bool on, string? why = null)
    {
        working = on;
        NameStep();
        error.Text = why ?? "";
        error.Visibility = why is null ? Visibility.Collapsed : Visibility.Visible;
    }

    /// What is chosen for the style as it is made, the box's plane and the buttons: asked again in another one.
    public void Dress()
    {
        box.Background = PickerSpace.Field;
        NameStep();
    }

    private void NameStep()
    {
        var cancel = ActionButton.Quiet(Tr("취소", "Cancel"), "Esc", leave);
        var go = ActionButton.Primary(working ? Tr("만드는 중…", "Starting…") : Tr("새 스레드 만들기", "Start thread"), "Ctrl+Enter", start);
        go.Opacity = working ? 0.6 : 1;
        ((InvokeBorder)cancel).TakeKeyboard();
        ((InvokeBorder)go).TakeKeyboard();
        foot.Child = ActionButton.Line(cancel, go);
    }
}
