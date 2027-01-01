using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Bloom.App;
using Bloom.Search;

namespace Bloom.Ui;

/// The tools the rail opens in the launcher itself: 계산기 and 미니 플레이어 with their own view in the place of the list, 메모
/// (Launcher.Notes.cs) and 단축키 as lists. 창으로 열기 takes any of them on in its own window beside the launcher.
internal sealed partial class Launcher
{
    private ITool? hosted; // the tool whose view stands there now
    private readonly Grid hostedArea = new() { Visibility = Visibility.Collapsed };
    internal ITool? HostedForQa => hosted;

    /// The tool the view of `mode` is, made as it opens; the one of the view left goes.
    private void HostTool(Mode mode)
    {
        if (mode != Mode) LetGoHosted();
        if (hosted is null && View(mode).Tool is { } make)
        {
            hosted = make();
            hostedArea.Children.Add(hosted.View);
        }
        hostedArea.Visibility = hosted is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void LetGoHosted()
    {
        if (hosted is not { } tool) return;
        hosted = null;
        hostedArea.Children.Clear();
        tool.Closed();
        hintKey = null; // what it had at the line's end goes with it
    }

    /// 창으로 열기: what the view shows goes on in the tool's own window, and the launcher goes home.
    internal void MoveToWindow()
    {
        if (View(Mode).Window is not { } window) return;
        var (key, state) = window();
        Go(Mode.Root);
        host.Tools.Open(key, state);
    }

    /// The music files on this PC, in the file search.
    internal void FindMusic()
    {
        SetFileKind(Engine.MusicKind);
        host.OpenView(Mode.Files);
    }

    /// A key in one of these views, before the list's own; whether it ends here. The tool's controls and the open note keep
    /// every key that is not the launcher's.
    private bool ToolKey(KeyEventArgs e, Key key, ModifierKeys mods)
    {
        if (View(Mode).Window is null) return false;
        if (key == Key.O && mods == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            if (!e.IsRepeat) MoveToWindow();
            return e.Handled = true;
        }
        if (Mode == Mode.Notes && key == Key.N && mods == ModifierKeys.Control)
        {
            if (!e.IsRepeat) NewNote();
            return e.Handled = true;
        }
        if (!hostedArea.IsKeyboardFocusWithin && notePage?.IsKeyboardFocusWithin != true) return false;
        e.Handled = (hosted as IWholeTool)?.TakesKey(key) == true || OverTool(e, key, mods);
        return true;
    }

    /// The launcher's own keys while the keyboard is in the tool or the note.
    private bool OverTool(KeyEventArgs e, Key key, ModifierKeys mods)
    {
        if (key == Key.Escape)
        {
            // from what is typed or pressed back to the line, and from there home
            if (box.IsVisible || e.OriginalSource is TextBoxBase) FocusBox();
            else BackFromList();
        }
        else if (key == Key.F6 && mods is ModifierKeys.None or ModifierKeys.Shift) StepFocus(mods == ModifierKeys.Shift);
        else if (key == Key.K && mods == ModifierKeys.Control) OpenActions();
        else if (Mode == Mode.Notes && key is Key.D0 or Key.NumPad0) return false; // Ctrl+0: the size of the note's own letters
        else return GlobalKey(key, mods);
        return true;
    }
}
