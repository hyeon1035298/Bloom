using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// Home uses the launcher's search line. Page navigation belongs in the footer;
/// shortcuts that need more than an icon live in the menu, not in a second toolbar.
internal sealed partial class Launcher
{
    private (string Lang, int Theme)? shelfKey;
    private SmoothBorder? homeShortcuts;
    private Segmented? workspaceTabs;
    private bool showInsights;
    private readonly MotionTrack insightsArrival = new();
    private ScrollViewer? insightsPage;

    private void UpdateShelf()
    {
        bool usage = !HomeEditing && (Features.Shows("usage") || Features.Shows("tokens"));
        if (!usage && showInsights) SetInsights(false);
        if (insightsPage is { } page && showingTokens != InsightsCountTokens)
        {
            // Feature settings can change in a second window while the launcher is pinned.
            insightClock = null;
            page.Content = NewInsights();
        }
        shelfHost.Visibility = usage ? Visibility.Visible : Visibility.Collapsed;
        footContext.Visibility = usage || HomeEditing || HomeBook.Count > 1 ? Visibility.Collapsed : Visibility.Visible;
        if (homeShortcuts is not null)
            ShowCornerAction(homeShortcuts, !HomeEditing && (Features.On("chat") || Features.Shows("cmd:files")));
        var key = (Lang.Code, Theme.Changes);
        if (!usage || shelfKey == key) return;
        shelfKey = key;
        if (shelfHost.IsKeyboardFocusWithin) FocusBox();
        shelfHost.Children.Clear();
        var tabs = new Segmented([("home", Tr("홈", "Home")), ("usage", Tr("AI 사용량", "AI Usage"))], showInsights ? "usage" : "home")
        {
            MinWidth = 168,
            VerticalAlignment = VerticalAlignment.Center,
        };
        tabs.Fill();
        tabs.Picked += value => SetInsights(value == "usage");
        tabs.TakeKeyboard();
        workspaceTabs = tabs;
        shelfHost.Children.Add(tabs);
    }

    private void OpenHomeShortcuts()
    {
        string title = Tr("더보기", "More");
        if (actions.IsOpen && actions.Heading == title)
        {
            actions.Close();
            return;
        }
        var items = new System.Collections.Generic.List<ActionItem>();
        if (Features.On("chat"))
        {
            items.Add(new ActionItem { Title = Tr("AI에게 묻기", "Ask AI"), Glyph = G.Chat, Keys = "Tab", StayOpen = true, Run = () => AskFromLine(false) });
            if (host.Chats is not null)
            {
                var name = T3ModelMenu.ChipWords(host.Chats.T3, thread, CurrentModel).Name;
                if (name.Length != 0) items.Add(new ActionItem { Title = name, Glyph = G.Model, StayOpen = true, Run = ChooseHomeModel });
            }
            items.Add(new ActionItem { Title = Tr("파일과 사진 첨부", "Attach files or images"), Glyph = G.Attach, StayOpen = true, Run = PickFiles });
        }
        if (Features.Shows("cmd:files") && SystemItems.Find("cmd:files") is { } files)
            items.Add(new ActionItem { Title = files.Title, Glyph = files.Glyph, StayOpen = true, Run = () => Go(Mode.Files) });
        if (items.Count > 0) Choose(title, items, homeShortcuts);
    }

    private void ChooseHomeModel()
    {
        if (Mode != Mode.Chat) AskFromLine(false);
        if (Mode == Mode.Chat) PickModel();
    }

    private void SetInsights(bool value)
    {
        if (showInsights == value) return;
        showInsights = value;
        footActions.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
        PageNames();
        workspaceTabs?.Set(value ? "usage" : "home");
        if (insightsPage is not null)
        {
            insightsArrival.Stop();
            body.Children.Remove(insightsPage);
            insightsPage = null;
            insightClock = null;
        }
        contentCard.Visibility = value ? Visibility.Hidden : Visibility.Visible;
        if (!value)
        {
            RememberHomePointer();
            return;
        }
        ChooseNoRow();
        UpdateChrome();
        var shift = new TranslateTransform();
        insightsPage = new UsageScroll
        {
            Content = NewInsights(),
            Template = BodyScroll,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false,
            RenderTransform = shift,
        };
        FitBodyBars();
        body.Children.Insert(body.Children.IndexOf(contentCard) + 1, insightsPage);
        insightsArrival.Play(insightsPage, 180, t => shift.Y = 4 * (1 - Motion.Out(t)));
    }

    // Keep window shortcuts, not row actions from the home underneath.
    internal static bool InsightsGlobal(Key key, ModifierKeys mods) =>
        key == Key.F6 && mods is ModifierKeys.None or ModifierKeys.Shift ||
        mods == ModifierKeys.Control && key is Key.F or Key.E or Key.OemComma or Key.P or Key.J
            or Key.OemPlus or Key.Add or Key.OemMinus or Key.Subtract or Key.D0 or Key.NumPad0;

    private bool InsightsKey(Key key)
    {
        if (!showInsights || insightsPage is null) return false;
        switch (key)
        {
            case Key.Escape: SetInsights(false); FocusBox(); break;
            case Key.Up: insightsPage.LineUp(); break;
            case Key.Down: insightsPage.LineDown(); break;
            case Key.PageUp: insightsPage.PageUp(); break;
            case Key.PageDown: insightsPage.PageDown(); break;
            case Key.Enter when box.IsKeyboardFocusWithin:
                if (Features.On("chat")) AskFromLine(false);
                break;
            case Key.Left or Key.Right when box.IsKeyboardFocusWithin: break;
            default: return false;
        }
        return true;
    }
}
