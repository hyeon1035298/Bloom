using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui.Board;

/// A row of the window's side to press (a board, a line of the outline): a plane under the pointer, and on the one that is
/// open a plane that stays.
internal sealed class BoardSideRow : InvokeBorder
{
    private bool chosen, held;

    public BoardSideRow(Action press, UIElement content) : base(press)
    {
        Child = content;
        Role = () => Radii.Row;
        Look = _ =>
        {
            if (chosen) SelectedTone.Again(Child);
            Paint();
        };
        ButtonPress.On(this, _ => Paint());
        TakePointer();
        TakeKeyboard();
        ToolTipService.SetShowsToolTipOnKeyboardFocus(this, true);
        IsKeyboardFocusWithinChanged += (_, _) => LitChanged?.Invoke();
    }

    /// The pointer or the keyboard is on it, or the menu it opened is open.
    public bool Lit => IsMouseOver || IsKeyboardFocusWithin || held;

    public event Action? LitChanged;

    /// The one that is open.
    public bool Chosen
    {
        set
        {
            if (chosen == value) return;
            chosen = value;
            ChoiceOutline = chosen;
            AutomationProperties.SetItemStatus(this, value ? Tr("선택됨", "Selected") : "");
            SelectedTone.Set(Child, value);
            Paint();
        }
    }

    /// The menu it opened is open: it stays lit as under the pointer.
    public bool Held
    {
        set
        {
            held = value;
            Paint();
        }
    }

    /// Tab stops once at the rows in `list`, and ↑ ↓ go from one to the next.
    public static void TakeArrows(Panel list)
    {
        KeyboardNavigation.SetTabNavigation(list, KeyboardNavigationMode.Once);
        KeyboardNavigation.SetDirectionalNavigation(list, KeyboardNavigationMode.Contained);
    }

    private void Paint()
    {
        Background = chosen ? Theme.P.Selected : IsMouseOver || held ? Theme.P.Hover : Brushes.Transparent;
        LitChanged?.Invoke();
    }
}
