using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Shell;

namespace Bloom.Ui;

/// A small, solid, non-resizable window. The heading is its caption. Only the choice at the
/// right advances the dialog, and a destructive action has the left edge to itself.
internal abstract class SheetWindow : Window
{
    protected const double Pad = 24;
    private const double HeadingHeight = 30;

    /// Of the room over the choices, what lies in the part that scrolls: a focus ring round its last field is whole there.
    private const double RingRoom = 6;

    private readonly SmoothBorder sheet;
    private readonly DockPanel all = new();

    /// How tall its screen lets it be.
    protected double Most { get; } = double.PositiveInfinity;

    protected StackPanel Body { get; } = new();
    protected TextBlock Heading { get; }
    protected TextBlock Description { get; }

    protected SheetWindow(Window? owner, string title, string text, double width = 0)
    {
        Title = title;
        Width = width > 0 ? width : 460;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        if (owner is { IsVisible: true }) Owner = owner;
        ShowInTaskbar = Owner is null;
        WindowStartupLocation = Owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
        Shots.TrackIcon(this);
        GlassFrame.Prepare(this, moves: false);
        WindowStyle = WindowStyle.None;
        WindowChrome.GetWindowChrome(this)!.CaptionHeight = Pad + HeadingHeight;
        // on a low screen the words scroll and the choices stay in sight
        if (OnMonitor.Room(Owner ?? this) is { } room) (MaxWidth, MaxHeight) = (room.Width, Most = room.Height);
        var words = PickerSpace.Scroller(Body);
        Body.Margin = new Thickness(Pad);
        all.Children.Add(words);
        sheet = new SmoothBorder { Child = all, Role = () => new CornerRadius(Radii.Small) };
        Content = sheet;
        Heading = Theme.T(Core.Hangul.KeepAll(title), 21, Theme.P.Text, Theme.Semi, false);
        TutorialParts.Lines(Heading, HeadingHeight);
        Heading.TextWrapping = TextWrapping.Wrap;
        Body.Children.Add(Heading);
        Description = Theme.T(Core.Hangul.KeepAll(text), 14, Theme.P.TextDim, ellipsis: false);
        TutorialParts.Lines(Description, 21);
        Description.TextWrapping = TextWrapping.Wrap;
        Description.Margin = new Thickness(0, 6, 0, 0);
        Body.Children.Add(Description);
        SourceInitialized += (_, _) =>
        {
            Paint();
            Theme.Changed += Paint;
        };
        Closed += (_, _) => Theme.Changed -= Paint;
    }

    private void Paint()
    {
        var handle = new WindowInteropHelper(this).Handle;
        var fill = OnMonitor.Offstage(Left) ? SheetPaint.Alone : WindowGlass.Apply(this, Theme.P.Dark, false,
            (w, h, zoomed) => WindowGlass.Whole(handle, w, h, zoomed, Radii.Small));
        SheetPaint.Piece(sheet, fill, Radii.Small);
    }

    protected void Actions(params SmoothBorder[] steps)
    {
        foreach (var step in steps)
            if (step is InvokeBorder key) key.TakeKeyboard();
        var buttons = ActionButton.Line(steps);
        Body.Margin = new Thickness(Pad, Pad, Pad, RingRoom);
        buttons.Margin = new Thickness(Pad, Pad - RingRoom, Pad, Pad);
        DockPanel.SetDock(buttons, Dock.Bottom);
        all.Children.Insert(0, buttons);
    }

    protected void SaveActions(Action save, Action? clear = null)
    {
        var cancel = ActionButton.Step(Tr("취소", "Cancel"), Close, ButtonTone.Plain);
        var keep = ActionButton.Step(Tr("저장", "Save"), save);
        if (clear is null) Actions(cancel, keep);
        else Actions(ActionButton.Step(Tr("지우기", "Clear"), clear, ButtonTone.Danger), cancel, keep);
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
            else if (e.Key == Key.Enter && !TutorialParts.TakesEnter(Keyboard.FocusedElement)) save();
            else return;
            e.Handled = true;
        };
    }
}
