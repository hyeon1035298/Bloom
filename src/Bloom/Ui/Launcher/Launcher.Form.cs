using System.Windows.Input;
using Bloom.App;

namespace Bloom.Ui;

/// The card lives in the content area, not in the list. A refresh of the launcher must not lose what is being typed.
internal sealed partial class Launcher
{
    private FormCard? editor;

    public void StartForm(FormSpec f)
    {
        if (!IsShowing) host.Summon();
        CloseForm();
        form = f;
        Go(Mode.Form);
    }

    private void ShowForm()
    {
        if (form is not { } f || editor is not null) return;
        ++renderVersion;
        afterReveal = null;
        drawTo = null;
        sections = [];
        sel = -1;
        inStrip = false;
        grids.Clear();
        ClearRows();
        contentCard.Bare = false;
        editor = new FormCard(f, CancelForm, SaveForm, on => host.Shortcuts?.Pause(on)) { Changed = KeepWriting };
        System.Windows.Controls.Grid.SetColumnSpan(editor, 2);
        content.Children.Add(editor);
    }

    private void CloseForm()
    {
        if (editor is not null)
        {
            editor.Close();
            content.Children.Remove(editor);
            editor = null;
        }
        form = null;
    }

    private void SaveForm()
    {
        if (form is not { } f || editor?.Ready() != true) return;
        editor.Close(); // let Bloom take its shortcuts back before Done registers a new one
        f.Done(f);
    }

    private void CancelForm() => Go(form?.Back ?? Mode.Root);

    private void KeepWriting()
    {
        if (form is not { Closing: true } f) return;
        f.Closing = false;
        UpdateChrome();
    }

    private void FormEscape()
    {
        if (form is not { Closing: false } f || editor?.Dirty != true)
        {
            CancelForm();
            return;
        }
        f.Closing = true;
        UpdateChrome();
        Announcements.Say(footContext, footContext.Text, "form");
    }

    private void FormNext()
    {
        if (form is not { } f) return;
        if (f.Step == f.Fields.Count - 1) SaveForm();
        else editor?.Next();
    }

    /// Return true for keys the editor keeps. An unhandled key still reaches the text box or the recorder itself.
    private bool FormKey(KeyEventArgs e, Key key, ModifierKeys mods)
    {
        if (editor is not { } card || form is not { } f) return false;
        // Esc ends a recording without abandoning the form. A shortcut being recorded is not a command either.
        if (card.Listening) return true;
        if (key == Key.Escape)
        {
            if (!e.IsRepeat) FormEscape();
            e.Handled = true;
            return true;
        }
        KeepWriting();
        if (key == Key.F6 && mods is ModifierKeys.None or ModifierKeys.Shift)
        {
            var from = Keyboard.FocusedElement as System.Windows.UIElement ?? box;
            if (!from.MoveFocus(new TraversalRequest(mods == ModifierKeys.Shift ? FocusNavigationDirection.Previous : FocusNavigationDirection.Next)))
                card.FocusField(f.Step);
            e.Handled = true;
            return true;
        }
        if (TutorialParts.TakesEnter(Keyboard.FocusedElement) && key is Key.Enter or Key.Space && mods == ModifierKeys.None) return true;
        if (key == Key.Tab && mods is ModifierKeys.None or ModifierKeys.Shift)
        {
            card.Next(back: mods == ModifierKeys.Shift);
            e.Handled = true;
            return true;
        }
        if (key == Key.Enter && mods == ModifierKeys.Control)
        {
            if (!e.IsRepeat) SaveForm();
            e.Handled = true;
            return true;
        }
        if (key == Key.Enter && mods == ModifierKeys.None && card.IsKeyboardFocusWithin)
        {
            if (f.Current.Lines > 1) return true;
            if (!e.IsRepeat) FormNext();
            e.Handled = true;
            return true;
        }
        return false;
    }
}
