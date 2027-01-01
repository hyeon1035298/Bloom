using System;
using System.Windows;
using System.Windows.Input;
using Bloom.App;

namespace Bloom.Ui;

/// Ctrl+W closes any window with a caption of its own, whether Esc closes it too or not. What the keyboard is on goes
/// first: a field that takes down a shortcut, an open menu.
internal static class CloseKey
{
    public const string Combo = "Ctrl+W";

    /// The tooltip of the close button.
    public static string Tip => Tr("닫기", "Close") + $" ({Combo})";

    /// `close`: what closes a window its owner puts away (a tool's, ToolDock). Held down, the key closes one window, not the
    /// next ones behind it.
    public static void On(Window window, Action? close = null) => window.KeyDown += (_, e) =>
    {
        if (e.IsRepeat || !Closes(Hotkeys.Pressed(e), Keyboard.Modifiers)) return;
        e.Handled = true;
        (close ?? window.Close)();
    };

    /// Ctrl alone: with Alt it is AltGr, which types a letter on some keyboards.
    internal static bool Closes(Key key, ModifierKeys held) => key == Key.W && held == ModifierKeys.Control;
}
