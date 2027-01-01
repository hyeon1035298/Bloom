using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Bloom.Addons;
using Bloom.Search;

namespace Bloom.Ui;

/// The first line of 작업표시줄 꾸미기's card: the taskbar or its island, 되돌리기 and 완료.
internal sealed class TaskbarEditHead : Grid
{
    private const double High = 36;

    private readonly TaskbarEdit edit;
    private readonly Segmented view;
    private readonly InvokeBorder back;
    private readonly StackPanel actions = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
    private InvokeBorder done;
    private bool primary;

    public TaskbarEditHead(TaskbarEdit edit)
    {
        this.edit = edit;
        Height = High;
        view = new Segmented([(nameof(TaskbarView.Bar), Tr("작업표시줄", "Taskbar")), (nameof(TaskbarView.Island), Tr("숨김 아일랜드", "Hidden Island"))], edit.View.ToString(), form: SegmentedForm.Line)
        {
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        view.Picked += Look;
        view.TakeKeyboard(arrows: true);
        if (edit.Schema["island.enabled"] is not null) Children.Add(view);

        back = Button(G.Undo, Tr("되돌리기", "Undo"), edit.Undo);
        back.Margin = default;
        back.ToolTip = Tr("되돌리기 (Ctrl+Z)", "Undo (Ctrl+Z)");
        AutomationProperties.SetAcceleratorKey(back, "Ctrl+Z");
        actions.Children.Add(back);
        actions.Children.Add(done = Done());
        Children.Add(actions);
        Follow();
    }

    // A folder being made or a question being answered has its own main step.
    private bool DoneIsMain => !edit.Folder.New && edit.Folder.Confirm is null;

    private InvokeBorder Done()
    {
        primary = DoneIsMain;
        var button = (InvokeBorder)ActionButton.Make(Tr("완료", "Done"), primary, edit.Close);
        button.TakeKeyboard();
        return button;
    }

    /// Whether there is something to take back.
    public void Follow()
    {
        if (primary != DoneIsMain)
        {
            bool focused = done.IsKeyboardFocused;
            actions.Children.Remove(done);
            actions.Children.Add(done = Done());
            if (focused) done.Focus();
        }
        bool can = edit.CanUndo;
        if (!can && back.IsKeyboardFocused) done.Focus(); // a button that is off lets the keyboard go
        back.IsEnabled = can;
        back.Opacity = can ? 1 : ButtonLook.Unusable;
    }

    private void Look(string picked) => edit.Look(Enum.Parse<TaskbarView>(picked));

    internal static InvokeBorder Button(char glyph, string label, Action click)
    {
        var b = (InvokeBorder)ActionButton.Make(label, false, click);
        var icon = Theme.Glyph(glyph, 12, Theme.P.TextDim);
        icon.Margin = new Thickness(0, 0, ActionButton.Gap, 0);
        var words = b.Child;
        b.Child = null;
        b.Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { icon, words } };
        b.VerticalAlignment = VerticalAlignment.Center;
        b.TakeKeyboard();
        return b;
    }
}
