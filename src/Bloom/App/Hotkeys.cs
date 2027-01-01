using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using System.Windows.Interop;
using Bloom.Native;

namespace Bloom.App;

/// Global shortcuts picked in the settings ("ctrl+alt+o" …), registered on one message window.
/// Each has a status for the settings line: ok | taken (another app has it) | off.
internal sealed class Hotkeys : IDisposable
{
    private readonly HwndSource window;
    private readonly Dictionary<int, Action> actions = new();
    private readonly Dictionary<string, Bound> byName = new();
    private readonly record struct Bound(int Id, string Status, string Combo, Action Pressed); // Id 0: not registered
    private const int FirstId = 0x200, LastId = 0xBFFF;
    private int nextId = FirstId;
    private bool paused;

    public Hotkeys()
    {
        window = new HwndSource(new HwndSourceParameters("BloomHotkeys") { ParentWindow = Win32.HWND_MESSAGE, Width = 0, Height = 0, WindowStyle = 0 });
        window.AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
        {
            if (msg == (int)Win32.WM_HOTKEY && !paused && actions.TryGetValue((int)w.ToInt64(), out var a))
            {
                EcoMode.Off(); // whatever the shortcut opens is made at full speed; Host turns it on again once all hides
                a();
                handled = true;
            }
            return IntPtr.Zero;
        });
    }

    /// (Re)binds `name` to `combo`; "off" or an unknown combo frees it.
    public void Set(string name, string combo, Action pressed)
    {
        if (byName.TryGetValue(name, out var old))
        {
            if (!paused && old.Id != 0) Win32.UnregisterHotKey(window.Handle, old.Id);
            actions.Remove(old.Id);
            byName.Remove(name);
        }
        if (Parse(combo) is not { } k)
        {
            byName[name] = new(0, "off", "off", pressed);
            return;
        }
        int id = TakeId(ref nextId, actions);
        bool ok = id != 0 && (paused || Win32.RegisterHotKey(window.Handle, id, k.mods | Win32.MOD_NOREPEAT, k.vk));
        if (ok) actions[id] = pressed;
        byName[name] = new(ok ? id : 0, ok ? "ok" : "taken", combo, pressed);
    }

    /// A shortcut taken by another program may be tried for days. Stay within the application range
    /// even then, avoiding ids still in use (including while paused).
    internal static int TakeId(ref int next, Dictionary<int, Action> taken)
    {
        for (int left = taken.Count; left >= 0; left--)
        {
            int id = next;
            next = id == LastId ? FirstId : id + 1;
            if (!taken.ContainsKey(id)) return id;
        }
        return 0;
    }

    /// Asks Windows once more for the shortcuts another app had: Windows does not tell when that app lets go of them. Not
    /// while Bloom has let go of its own (Pause).
    public void AskAgain()
    {
        if (paused) return;
        foreach (var (name, bound) in byName.ToList())
            if (bound.Status == "taken") Set(name, bound.Combo, bound.Pressed);
    }

    /// While a shortcut is being pressed in (KeyRecorder), Bloom lets go of its own so a combo it holds reaches the
    /// window instead of running; afterwards they are taken again (one another app grabbed meanwhile reads as taken).
    public void Pause(bool on)
    {
        if (on == paused) return;
        paused = on; // a refresh can replace all the shortcuts while the recorder still has focus
        foreach (var (name, bound) in byName.ToList())
        {
            var (id, _, combo, _) = bound;
            if (id == 0) continue;
            if (on) Win32.UnregisterHotKey(window.Handle, id);
            else if (Parse(combo) is not { } k || !Win32.RegisterHotKey(window.Handle, id, k.mods | Win32.MOD_NOREPEAT, k.vk))
            {
                actions.Remove(id);
                byName[name] = bound with { Id = 0, Status = "taken" };
            }
        }
    }

    public string Status(string name) => byName.TryGetValue(name, out var s) ? s.Status : "off";

    /// The name holding `combo` in Bloom (registered or wanted), or null.
    public string? Owner(string combo)
    {
        foreach (var (name, bound) in byName)
            if (bound.Status != "off" && bound.Combo == combo) return name;
        return null;
    }

    /// Free the old set before taking the new one: two commands may have exchanged keys.
    public void Clear()
    {
        if (!paused)
            foreach (int id in actions.Keys) Win32.UnregisterHotKey(window.Handle, id);
        actions.Clear();
        byName.Clear();
    }

    /// "Ctrl + Alt + M", "alt+shift+f5", "컨트롤+알트+M", "PrtSc" → "ctrl+alt+m" (modifiers in one order); null when it
    /// isn't a combo Windows can register (one key, and a modifier unless the key types nothing: KeyNames.Alone).
    public static string? Normal(string typed)
    {
        var parts = new List<string>();
        string input = typed.ToLowerInvariant().Replace(" ", "", StringComparison.Ordinal);
        // An item's editor opens with the key caps. The last + in Num + isn't a separator.
        if (input.EndsWith("num+", StringComparison.Ordinal)) input = input[..^1] + "plus";
        foreach (string raw in input.Split('+', StringSplitOptions.RemoveEmptyEntries))
            parts.Add(raw switch
            {
                "control" or "ctl" or "컨트롤" => "ctrl",
                "알트" => "alt",
                "시프트" => "shift",
                "windows" or "윈도우" or "윈도" => "win",
                "스페이스" or "spacebar" => "space",
                "prtsc" or "prtscn" or "printscr" or "print" => "printscreen",
                "del" => "delete",
                "ins" => "insert",
                "pgup" => "pageup",
                "pgdn" => "pagedown",
                "escape" => "esc",
                "return" => "enter",
                "↑" => "up",
                "↓" => "down",
                "←" => "left",
                "→" => "right",
                "num*" => "numtimes",
                "num-" => "numminus",
                "num/" => "numslash",
                "num." => "numdot",
                _ => raw,
            });
        string[] order = { "ctrl", "alt", "shift", "win" };
        var mods = Array.FindAll(order, parts.Contains);
        var keys = parts.FindAll(p => Array.IndexOf(order, p) < 0);
        if (keys.Count != 1) return null;
        string combo = string.Join("+", mods.Append(keys[0]));
        return Parse(combo) is null ? null : combo;
    }

    /// A key pressed with the modifiers held → "ctrl+alt+m", "printscreen", or null when Windows can't register it (a
    /// modifier alone, a typing key without a modifier). Win is read from the keys themselves (WPF's modifiers leave it out).
    public static string? FromKey(Key key, ModifierKeys mods)
    {
        if (KeyNames.Name(key) is not { } k) return null;
        var parts = new List<string>();
        if ((mods & ModifierKeys.Control) != 0) parts.Add("ctrl");
        if ((mods & ModifierKeys.Alt) != 0) parts.Add("alt");
        if ((mods & ModifierKeys.Shift) != 0) parts.Add("shift");
        if ((mods & ModifierKeys.Windows) != 0 || Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)) parts.Add("win");
        if (parts.Count == 0 && !KeyNames.Alone(k)) return null;
        parts.Add(k);
        return string.Join("+", parts);
    }

    /// AltGr reaches WPF as Ctrl+Alt. Leave it to typing, except in a recorder or an explicitly registered shortcut.
    internal static bool AltGr(ModifierKeys mods) => (mods & (ModifierKeys.Control | ModifierKeys.Alt)) == (ModifierKeys.Control | ModifierKeys.Alt);

    /// The key a key event is really about (Alt combos come as System, the IME's as ImeProcessed). PrintScreen reaches
    /// WPF only as a key going up, so a shortcut being pressed in takes it there (and only there, never twice).
    public static Key Pressed(KeyEventArgs e) => e.Key switch { Key.System => e.SystemKey, Key.ImeProcessed => e.ImeProcessedKey, Key.DeadCharProcessed => e.DeadCharProcessedKey, _ => e.Key };

    /// The modifiers held right now as a label to show while a shortcut is pressed in: "Ctrl+Alt+".
    public static string Held(ModifierKeys mods)
    {
        string s = "";
        if ((mods & ModifierKeys.Control) != 0) s += "Ctrl+";
        if ((mods & ModifierKeys.Alt) != 0) s += "Alt+";
        if ((mods & ModifierKeys.Shift) != 0) s += "Shift+";
        if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)) s += "Win+";
        return s;
    }

    /// "ctrl+alt+o" → (MOD_CONTROL | MOD_ALT, 'O'), "printscreen" → (0, VK_SNAPSHOT): any key KeyNames knows, with a
    /// modifier unless it types nothing.
    public static (uint mods, uint vk)? Parse(string combo)
    {
        if (string.IsNullOrWhiteSpace(combo) || combo == "off") return null;
        uint mods = 0, vk = 0;
        string? key = null;
        foreach (string part in combo.ToLowerInvariant().Split('+', StringSplitOptions.RemoveEmptyEntries))
        {
            switch (part)
            {
                case "ctrl": mods |= Win32.MOD_CONTROL; break;
                case "alt": mods |= Win32.MOD_ALT; break;
                case "shift": mods |= Win32.MOD_SHIFT; break;
                case "win": mods |= Win32.MOD_WIN; break;
                default:
                    if (key is not null || KeyNames.Of(part) is not { } k) return null;
                    key = part;
                    vk = (uint)KeyInterop.VirtualKeyFromKey(k);
                    break;
            }
        }
        if (key is null || vk == 0 || mods == 0 && !KeyNames.Alone(key)) return null;
        return (mods, vk);
    }

    /// Parse's other way: (MOD_CONTROL | MOD_ALT, VK_UP) → "ctrl+alt+up"; "off" for vk 0 or a key KeyNames doesn't know.
    public static string Combo(uint mods, uint vk)
    {
        if (vk == 0 || KeyNames.Name(KeyInterop.KeyFromVirtualKey((int)vk)) is not { } k) return "off";
        var parts = new List<string>();
        if ((mods & Win32.MOD_CONTROL) != 0) parts.Add("ctrl");
        if ((mods & Win32.MOD_ALT) != 0) parts.Add("alt");
        if ((mods & Win32.MOD_SHIFT) != 0) parts.Add("shift");
        if ((mods & Win32.MOD_WIN) != 0) parts.Add("win");
        parts.Add(k);
        return string.Join("+", parts);
    }

    /// "ctrl+alt+o" → "Ctrl+Alt+O", "printscreen" → "PrintScreen"
    public static string Label(string combo) => combo == "off" ? Tr("끔", "Off") : string.Join("+", Parts(combo));

    /// Each key of a combo as it is labelled ("ctrl+numplus" → Ctrl, Num +): one key cap each.
    public static string[] Parts(string combo) =>
        Array.ConvertAll(combo.Split('+'), p => p switch { "ctrl" => "Ctrl", "alt" => "Alt", "shift" => "Shift", "win" => "Win", _ => KeyNames.Label(p) });

    public void Dispose()
    {
        Clear();
        window.Dispose();
    }
}
