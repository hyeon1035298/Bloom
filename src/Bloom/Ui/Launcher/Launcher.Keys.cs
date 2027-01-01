using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// Keyboard: the search box's own keys, the list's, the chat's.
internal sealed partial class Launcher
{
    // ── keyboard ────────────────────────────────────────────────────────────────────────────────
    private readonly SearchRecall recall = new();
    private bool recalling;

    /// A single stop has no previous row. Elsewhere ↑ still wraps through every block, and Ctrl+↑ recalls instead.
    private bool Recall(Key key, ModifierKeys mods)
    {
        if (Mode != Mode.Root || EditsHome || key is not (Key.Up or Key.Down)) return false;
        if (mods != ModifierKeys.Control && (mods != ModifierKeys.None || key != Key.Up || box.Text.Length != 0 ||
            drawTo is not null || rows.Count + strips.Count > 1 || inStrip && strip!.NextLine(stripSel, -1) >= 0)) return false;
        if (recall.Step(key == Key.Up, box.Text, box.SelectionLength) is not { } text) return false;
        recalling = true;
        try
        {
            box.Text = text;
            box.SelectAll();
        }
        finally { recalling = false; }
        return true;
    }

    /// Ctrl+Tab switches pages or categories. When there is nowhere to go it must not send the search to a chat.
    internal static bool BoxTab(Mode mode, ModifierKeys mods, bool repeat) =>
        mods is ModifierKeys.None or ModifierKeys.Shift && (!repeat || mode == Mode.Calendar);

    private void OnBoxKey(object sender, KeyEventArgs e)
    {
        if (Hotkeys.AltGr(Keyboard.Modifiers)) return;
        if (showInsights && (e.Key != Key.Tab || !Bloom.Core.Features.On("chat"))) return;
        if (e.Key == Key.Tab && !BoxTab(Mode, Keyboard.Modifiers, e.IsRepeat))
        {
            e.Handled = true;
            return;
        }
        if (InComposer && e.Key == Key.Tab) return; // normal focus traversal through the tools
        // keys the TextBox would otherwise consume
        if (e.Key == Key.Tab && Mode == Mode.Root && PathInput.Looks(box.Text))
        {
            // a typed path: Tab goes into the selected folder (never to the AI)
            if (Engine.DigInto(box.Text, Selected) is { } into)
            {
                box.Text = into;
                box.CaretIndex = into.Length;
            }
            e.Handled = true;
        }
        else if (e.Key == Key.Tab && Mode == Mode.Root && Bloom.Core.Features.On("chat"))
        {
            AskFromLine((Keyboard.Modifiers & ModifierKeys.Shift) != 0);
            e.Handled = true;
        }
        else if (DayRowKey(e.Key))
        {
            e.Handled = true;
        }
        else if (e.Key == Key.Tab)
        {
            RunTab();
            e.Handled = true;
        }
        else if (e.Key == Key.Back && box.Text.Length == 0 && Mode is not Mode.Root and not Mode.Chat)
        {
            if (!e.IsRepeat) Go(Mode.Root); // held to empty the line, it stays in the view
            e.Handled = true;
        }
    }

    /// Tab picks up the current conversation, Shift+Tab starts a new one.
    private void AskFromLine(bool fresh)
    {
        string q = box.Text.Trim();
        if (q.Length == 0 && !fresh && QuickPending) ShowChat(thread!);
        else if (q.Length > 0) host.Ask(q, null, fresh);
        else host.OpenChat(fresh ? null : host.TabThread);
    }

    private void BackFromList()
    {
        if (Mode != Mode.Root) Go(Mode.Root);
        else if (box.Text.Length > 0) box.Clear();
        else Dismiss();
    }

    /// The files for the file view's line and kind are still looked for: the list has the last ones, which are not what is
    /// asked for now.
    private bool FilesOnTheirWay => Mode == Mode.Files && work.Working;

    /// Enter (`keys`: null), Shift+Enter, Ctrl+Enter, Ctrl+Shift+Enter on the chosen row; nothing while its list is the
    /// last line's. Shift+Enter is an app's own step while it has a window open (Engine.AnewKeys), and as much a choice
    /// for the line typed as Enter; on every other row it is Enter.
    private void RunEnter(string? keys)
    {
        if (FilesOnTheirWay) return;
        if (hosted is CalcTool calc)
        {
            calc.Keep();
            return;
        }
        if (keys == Engine.AnewKeys)
        {
            if (Selected is { Windows: not null } app) QueryMemory.Learn(box.Text, app.Id);
            else keys = null;
        }
        RunSelected(keys);
    }

    /// Tab in a tool's list: the chosen item's own step on that key (a file goes to the AI), and in the file view with no
    /// file chosen the words typed. Nothing while the files are on their way: neither a file of the last ones nor the
    /// words alone are what is asked about. In the notes it goes on to the text beside the list, and in a tool that has the
    /// list's place to its first control.
    private void RunTab()
    {
        if (FilesOnTheirWay) return;
        if (hosted is not null) StepFocus((Keyboard.Modifiers & ModifierKeys.Shift) != 0);
        else if (Mode == Mode.Notes) WriteNote();
        else if (Selected is { } item && ActionsFor(item).Find(a => a.Keys == "Tab") is { } act) RunAction(act);
        else if (Mode == Mode.Files && box.Text.Trim() is { Length: > 0 } words && Bloom.Core.Features.On("chat"))
            host.Ask(words, null, (Keyboard.Modifiers & ModifierKeys.Shift) != 0);
    }

    /// A removal can put another clip, favorite or window under the cursor. It needs another press of its own. A timer goes
    /// with Ctrl+Backspace as well.
    internal bool RemoveKey(Key key, ModifierKeys mods, bool repeat)
    {
        if (mods != ModifierKeys.Control) return false;
        string? action = key switch
        {
            Key.Delete => "Ctrl+Delete",
            Key.W => "Ctrl+W",
            Key.Back when Selected is { MoreActions: not null } timer && timer.Id.StartsWith("timer:", StringComparison.Ordinal) => "Ctrl+Delete",
            _ => null,
        };
        if (action is null) return false;
        if (!repeat) RunSelected(action);
        return true;
    }

    private bool pressedInNote; // the key that is down was pressed in a note's text

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (!e.IsRepeat) pressedInNote = WritesNote;
        var mods = Keyboard.Modifiers;
        if (Hotkeys.AltGr(mods)) return;
        bool ctrl = (mods & ModifierKeys.Control) != 0, shift = (mods & ModifierKeys.Shift) != 0;
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        // A key that opened or closed a menu must not also run the choice or dismiss the view underneath it, nor one that
        // led into a note's text write there.
        if (e.IsRepeat && (key == Key.Escape || (WritesNote ? !pressedInNote : key == Key.Enter && Mode is not (Mode.Form or Mode.Board) && !(Mode == Mode.Chat && shift))))
        {
            e.Handled = true;
            return;
        }
        if (pageName?.IsKeyboardFocusWithin == true)
        {
            if (key is Key.Enter or Key.Escape)
            {
                EndPageName(key == Key.Enter);
                FocusBox();
                e.Handled = true;
            }
            return;
        }
        if (accounts is { Naming: true }) return; // the name's own box has every key
        if (MenuKey(key, shift, ctrl))
        {
            e.Handled = true;
            return;
        }
        if (PickerKey(e, key)) return;
        if (actions.IsOpen)
        {
            if (ctrl && key == Key.J) OpenTools(); // the 도구 menu again: it closes
            else if (actions.HandleKey(key, e.IsRepeat)) e.Handled = true;
            if (ctrl && key == Key.J) e.Handled = true;
            return;
        }
        if (Mode == Mode.Board)
        {
            BoardKey(e, key, mods);
            return;
        }
        if (ToolKey(e, key, mods)) return;
        if (showInsights && !InsightsGlobal(key, mods))
        {
            if (mods == ModifierKeys.None && InsightsKey(key)) e.Handled = true;
            return; // let focused controls and the search field handle their own remaining keys
        }
        if (key == Key.Tab && ctrl && !Busy && AtHome && HomeBook.Count > 1)
        {
            AnotherPage(shift ? -1 : 1);
            e.Handled = true;
            return;
        }
        if (past.IsOpen && (mods & ModifierKeys.Alt) == 0 && PastKey(key, ctrl, shift)) // the earlier conversations' panel
        {
            e.Handled = true;
            return;
        }
        if (Mode == Mode.Form && FormKey(e, key, mods)) return;
        // Tab in the search line already opens a path or a chat. F6 reaches the other controls without
        // giving either up. A focused button sees its own Enter before the list or the composer does.
        if (key == Key.F6 && mods is ModifierKeys.None or ModifierKeys.Shift && Mode != Mode.Form)
        {
            e.Handled = true;
            StepFocus(shift);
            return;
        }
        // The question's answer box handles its own Enter and paste, not the draft in the launcher line.
        if (Mode == Mode.Chat && e.OriginalSource is System.Windows.Controls.Primitives.TextBoxBase field && field != box)
        {
            if (key == Key.Escape)
            {
                FocusBox();
                e.Handled = true;
            }
            return;
        }
        bool onPicker = InComposer && e.OriginalSource is PickChip;
        if (onPicker && key == Key.Down) return;
        if ((onPicker || TutorialParts.TakesEnter(Keyboard.FocusedElement)) && drawer?.IsKeyboardFocusWithin != true)
        {
            if (Hotkeys.Pressed(e) is Key.Space or Key.Enter && mods == ModifierKeys.None) return;
            if (key == Key.Escape)
            {
                FocusBox();
                e.Handled = true;
                return;
            }
            if (key == Key.Tab) return;
        }
        // Alt held: the digits of the rows Alt+1…9 run; Alt+digit runs one (AltGr is Ctrl+Alt: left to typing)
        if ((mods & ModifierKeys.Alt) != 0 && !ctrl && !EditsHome)
        {
            if (IsAlt(key))
            {
                ShowNumbers(true);
                e.Handled = true;
                return;
            }
            if (RunNumbered(key))
            {
                e.Handled = true;
                return;
            }
        }
        if (!Busy && DrawerKey(e, key, ctrl)) return; // while something is held Esc puts it back first
        if (key == Key.Escape && EditsHome) // in a form (✎ on a usage card) Esc leaves the form first
        {
            e.Handled = true;
            EditEscape();
            return;
        }
        if (ctrl && key == Key.E && Mode == Mode.Root && box.Text.Length == 0)
        {
            ToggleHomeEdit();
            e.Handled = true;
            return;
        }
        if (EditsHome && EditKey(key, ctrl, shift, (mods & ModifierKeys.Alt) != 0)) // Launcher.HomeEditKeys.cs
        {
            e.Handled = true;
            return;
        }
        if (key == Key.Z && mods == ModifierKeys.Control && TryUndo())
        {
            e.Handled = true;
            return;
        }
        if (key == Key.Escape)
        {
            e.Handled = true;
            BackFromList();
            return;
        }
        if (key == Key.F && mods == ModifierKeys.Control && Mode == Mode.Root && !EditsHome && !Busy)
        {
            FocusHomeSearch();
            e.Handled = true;
            return;
        }
        if (ctrl && key == Key.K)
        {
            OpenActions();
            e.Handled = true;
            return;
        }
        if (GlobalKey(key, mods))
        {
            e.Handled = true;
            return;
        }
        // a 디자인 실험실 block's drop row selected: what is copied goes to a new experiment (Launcher.HomeLab.cs)
        if (ctrl && !shift && key == Key.V && PasteToLab())
        {
            e.Handled = true;
            return;
        }
        if (Mode == Mode.Chat)
        {
            ChatKey(key, ctrl, shift, e);
            return;
        }
        if (Mode == Mode.Form) return;
        // Bloom Lens: 1–9 pick the action right away
        if (Mode == Mode.Lens && box.Text.Length == 0 && !ctrl && key is >= Key.D1 and <= Key.D9 && rows.Count >= key - Key.D1 + 1)
        {
            Select(key - Key.D1, false);
            RunSelected(null);
            e.Handled = true;
            return;
        }
        // 컬러 팔레트: ← → the swatch picked (its gradients below), − + one colour fewer or more
        if (Mode == Mode.Palette && box.Text.Length == 0 && !ctrl && host.Palette is { } palette)
        {
            int pick = key switch { Key.Left => -1, Key.Right => 1, _ => 0 };
            int more = key switch { Key.OemMinus or Key.Subtract => -1, Key.OemPlus or Key.Add => 1, _ => 0 };
            if (pick != 0) host.PickSwatch(palette.Selected + pick, false);
            else if (more != 0) _ = host.SetPaletteCount(palette.Count + more);
            if (pick != 0 || more != 0)
            {
                e.Handled = true;
                return;
            }
        }
        if (Mode == Mode.Files && ctrl && key == Key.Tab)
        {
            StepFileKind(shift ? -1 : 1);
            e.Handled = true;
            return;
        }
        if (grids.Count > 1 && ctrl && key == Key.Tab)
        {
            StepGrid(shift ? -1 : 1);
            e.Handled = true;
            return;
        }
        if (!ctrl && !shift && (GridKey(key) || PlaceKey(key)))
        {
            e.Handled = true;
            return;
        }
        if (Mode == Mode.Clipboard && ctrl && key == Key.Tab)
        {
            StepClipTab(); // two tabs: either way is the other one
            e.Handled = true;
            return;
        }
        if (Mode == Mode.Calendar && box.Text.Length == 0 && !shift)
        {
            DateTime? to = key switch
            {
                Key.Left => calDay.AddDays(ctrl ? -7 : -1),
                Key.Right => calDay.AddDays(ctrl ? 7 : 1),
                Key.Up when !ctrl => calDay.AddDays(-7),
                Key.Down when !ctrl => calDay.AddDays(7),
                Key.PageUp => calDay.AddMonths(-1),
                Key.PageDown => calDay.AddMonths(1),
                Key.Home => DateTime.Today,
                _ => null,
            };
            if (to is { } day)
            {
                CalendarGo(day);
                e.Handled = true;
                return;
            }
        }
        // The first arrow picks an item before a level can change or Up can recall a query.
        if (mods == ModifierKeys.None && (key == Key.Up || key is (Key.Left or Key.Right) && (box.IsKeyboardFocusWithin || shelfHost.IsKeyboardFocusWithin))
            && StartHomeSelection())
        {
            e.Handled = true;
            return;
        }
        if (VolumeKey(key, ctrl, shift))
        {
            e.Handled = true;
            return;
        }
        if (!inStrip && !ctrl && !shift && (key is Key.Left or Key.Right) && StepPart(key == Key.Right ? 1 : -1))
        {
            e.Handled = true;
            return;
        }
        // a job on the home: the one beside it (Launcher.HomeJobs.cs)
        if (!ctrl && !shift && (key is Key.Left or Key.Right) && StepJob(key == Key.Right ? 1 : -1))
        {
            e.Handled = true;
            return;
        }
        if (Recall(key, mods) || RemoveKey(key, mods, e.IsRepeat))
        {
            e.Handled = true;
            return;
        }
        switch (key)
        {
            case Key.Left when inStrip && ctrl && shift:
                if (Selected is { } fl) MoveFavorite(fl, -1);
                e.Handled = true;
                break;
            case Key.Right when inStrip && ctrl && shift:
                if (Selected is { } fr) MoveFavorite(fr, 1);
                e.Handled = true;
                break;
            case Key.Left when inStrip:
                SelectStrip(stripSel - 1);
                e.Handled = true;
                break;
            case Key.Right when inStrip:
                SelectStrip(stripSel + 1);
                e.Handled = true;
                break;
            case Key.Left or Key.Right when mods == ModifierKeys.None && PicksHome && !showInsights && sel >= 0
                && (box.IsKeyboardFocusWithin || shelfHost.IsKeyboardFocusWithin):
                // A row that has no horizontal action must not hand the arrow to WPF focus navigation.
                e.Handled = true;
                break;
            case >= Key.D1 and <= Key.D9 when ctrl && !shift && Mode == Mode.Root:
                RunFavorite(key - Key.D1);
                e.Handled = true;
                break;
            case Key.Down when ctrl && shift:
                if (Selected is { } d) MoveFavorite(d, 1);
                e.Handled = true;
                break;
            case Key.Up when ctrl && shift:
                if (Selected is { } u) MoveFavorite(u, -1);
                e.Handled = true;
                break;
            case Key.Down:
                Move(1);
                e.Handled = true;
                break;
            case Key.Up:
                Move(-1);
                e.Handled = true;
                break;
            case Key.PageDown:
                Move(8);
                e.Handled = true;
                break;
            case Key.PageUp:
                Move(-8);
                e.Handled = true;
                break;
            case Key.Enter:
                RunEnter(ctrl && shift ? "Ctrl+Shift+Enter" : ctrl ? "Ctrl+Enter" : shift ? Engine.AnewKeys : null);
                e.Handled = true;
                break;
            case Key.D when ctrl:
                if (Selected is { Pinnable: true } f) ToggleFavorite(f);
                else RunSelected("Ctrl+D"); // clipboard: pin
                e.Handled = true;
                break;
            case Key.S when ctrl:
                RunSelected("Ctrl+S");
                e.Handled = true;
                break;
            case Key.C when ctrl && shift:
                RunSelected("Ctrl+Shift+C");
                e.Handled = true;
                break;
            case Key.C when ctrl && box.SelectionLength == 0 && Selected is { } c:
                if (c.Kind == ItemKind.Calc)
                {
                    c.Run?.Invoke();
                    ShowToast(Tr("복사 완료", "Copied"));
                }
                else CopySelected(ActionsFor(c));
                e.Handled = true;
                break;
        }
    }

    /// The keys of the launcher whatever it shows: the settings, 📌, the 도구 menu, and Bloom's size (Ctrl+= bigger, Ctrl+-
    /// smaller, Ctrl+0 back to 100 %).
    private bool GlobalKey(Key key, ModifierKeys mods)
    {
        if ((mods & ModifierKeys.Control) == 0) return false;
        switch (key)
        {
            case Key.OemComma:
                host.OpenSettings();
                return true;
            case Key.P:
                SetPinned(!Pinned);
                return true;
            case Key.J:
                OpenTools();
                return true;
            case Key.OemPlus or Key.Add:
                Theme.StepScale(1);
                return true;
            case Key.OemMinus or Key.Subtract:
                Theme.StepScale(-1);
                return true;
            case Key.D0 or Key.NumPad0:
                Theme.SetScale(1);
                return true;
            default:
                return false;
        }
    }

    /// F6 and Shift+F6: the keyboard to the next control, or the one before.
    private void StepFocus(bool back)
    {
        var from = Keyboard.FocusedElement as UIElement ?? box;
        if (!from.MoveFocus(new TraversalRequest(back ? FocusNavigationDirection.Previous : FocusNavigationDirection.Next))) FocusBox();
    }

    /// Ctrl+C on a row: a file or folder itself, as in Explorer; of anything else what Ctrl+Shift+C copies (a link, a title).
    private void CopySelected(List<ActionItem> actions)
    {
        if (actions.Find(a => a.Keys == "Ctrl+C") is { } itself)
            itself.Run();
        else if (actions.Find(a => a.Keys == "Ctrl+Shift+C") is { } words)
        {
            words.Run();
            ShowToast(Tr("복사 완료", "Copied"));
        }
    }

    private void ChatKey(Key key, bool ctrl, bool shift, KeyEventArgs e)
    {
        switch (key)
        {
            case Key.Enter when !shift:
                SendChat();
                e.Handled = true;
                break;
            case Key.OemPeriod when ctrl:
                StopChat();
                e.Handled = true;
                break;
            case Key.N when ctrl:
                ShowChat(host.Chats.New());
                e.Handled = true;
                break;
            case Key.O when ctrl && shift:
                OpenInWindow();
                e.Handled = true;
                break;
            case Key.O when ctrl:
                PickFiles();
                e.Handled = true;
                break;
            case Key.V when ctrl && !shift:
                if (PasteAttachment()) e.Handled = true;
                break;
            case Key.L when ctrl:
                OpenPast();
                e.Handled = true;
                break;
            case Key.M when ctrl && shift:
                SwitchProvider();
                e.Handled = true;
                break;
            case Key.M when ctrl:
                PickModel();
                e.Handled = true;
                break;
            case Key.E when ctrl:
                CycleEffort();
                e.Handled = true;
                break;
            case Key.C when ctrl && shift:
                if (thread?.Messages.LastOrDefault(m => m.Role == "assistant" && m.Text.Length > 0) is { } last)
                {
                    Launch.Copy(last.Text);
                    ShowToast(Tr("답변 복사 완료", "Reply copied"));
                }
                e.Handled = true;
                break;
            case Key.Up when box.Text.Length == 0:
            case Key.PageUp when !InComposer || box.Text.Length == 0:
                chat.ScrollBy(-120);
                e.Handled = true;
                break;
            case Key.Down when box.Text.Length == 0:
            case Key.PageDown when !InComposer || box.Text.Length == 0:
                chat.ScrollBy(120);
                e.Handled = true;
                break;
        }
    }

    /// The search line folds pasted line breaks. The multiline composer keeps the actual breaks.
    private void OnBoxPaste(object sender, DataObjectPastingEventArgs e)
    {
        if (InComposer || Mode is not (Mode.Root or Mode.Chat)) return;
        if (e.SourceDataObject.GetData(DataFormats.UnicodeText) is not string text) return;
        if (FoldedLines.Paste(box, text)) e.CancelCommand();
    }
}
