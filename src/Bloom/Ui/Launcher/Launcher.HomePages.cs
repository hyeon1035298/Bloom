using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// Names beside the flower. The home in settings is always the first one.
internal sealed partial class Launcher
{
    /// What the names take of a narrow footer at most; they scroll in it.
    private const double PagesRoom = 240;

    private ScrollViewer? pageStrip;
    private HomeBook.Book? tabsOf;
    private bool pageEditing;
    private string? pagesLanguage;
    private TextBox? pageName;

    private bool AtHome => Mode == Mode.Root && box.Text.Length == 0;

    private void WirePages()
    {
        foot.PreviewMouseWheel += (_, e) =>
        {
            if (showInsights || !AtHome || Busy || HomeBook.Count < 2 || !Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) return;
            e.Handled = true;
            AnotherPage(e.Delta < 0 ? 1 : -1);
        };
    }

    private void AnotherPage(int by) => ShowPage((HomeBook.At + by + HomeBook.Count) % HomeBook.Count);

    private void ShowPage(int n)
    {
        if (Busy || n == HomeBook.At) return;
        CloseBlockMenu();
        HomeBook.Show(n);
        PageChanged();
    }

    private void PageChanged()
    {
        chosen = null;
        CloseBlockMenu();
        ForgetTrial();
        if (drawer is not null) DropDrawer();
        if (HomeEditing) PressFold(Home.Order().Any(w => w.On));
        FocusBox();
        Refresh(false);
        scroll.ScrollToTop();
    }

    private void ChangePages(Action act)
    {
        EditStep(null, act);
        HomeHistory.Turned();
        PageChanged();
    }

    private void PageNames()
    {
        bool show = !showInsights && AtHome && (HomeEditing || HomeBook.Count > 1);
        footContext.Visibility = show || shelfHost.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        if (!show)
        {
            if (pageStrip is not null) pageStrip.Visibility = Visibility.Collapsed;
            return;
        }
        if (pageStrip is null)
        {
            pageStrip = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Margin = new Thickness(11, 0, 8, 0),
                Focusable = false,
                VerticalAlignment = VerticalAlignment.Center,
            };
            pageStrip.PreviewMouseWheel += (_, e) =>
            {
                if (pageStrip.ScrollableWidth <= 0 || e.Handled) return;
                pageStrip.ScrollToHorizontalOffset(pageStrip.HorizontalOffset - e.Delta);
                e.Handled = true;
            };
            pageStrip.ScrollChanged += (_, _) => FitFooter();
            pageStrip.IsVisibleChanged += (_, _) => FitFooter();
            Grid.SetColumn(pageStrip, 1);
            foot.Children.Add(pageStrip);
        }
        pageStrip.Visibility = Visibility.Visible;
        if (ReferenceEquals(tabsOf, HomeBook.Kept) && pageEditing == HomeEditing && pagesLanguage == Lang.Code) return;
        (tabsOf, pageEditing, pagesLanguage) = (HomeBook.Kept, HomeEditing, Lang.Code);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        pageStrip.Content = row;
        InvokeBorder Add(string name, Action click, bool selected, char? sign = null)
        {
            var ink = selected ? Theme.P.Text : Theme.P.TextDim;
            var label = sign is { } glyph ? Theme.Glyph(glyph, 12, ink) : Theme.T(name, 13, ink);
            label.VerticalAlignment = VerticalAlignment.Center;
            label.MaxWidth = 120;
            var button = new InvokeBorder(click)
            {
                Child = label,
                Height = 28,
                Padding = new Thickness(10, 0, 10, 0),
                CornerRadius = Radii.Control(28),
                Margin = new Thickness(0, 0, 8, 0),
                Background = selected ? Theme.P.Btn : Brushes.Transparent,
                Cursor = Cursors.Hand,
                ToolTip = name,
            };
            button.TakeKeyboard();
            button.TakePointer();
            AutomationProperties.SetName(button, name);
            button.MouseEnter += (_, _) => button.Background = Theme.P.Hover;
            button.MouseLeave += (_, _) => button.Background = selected ? Theme.P.Btn : Brushes.Transparent;
            row.Children.Add(button);
            return button;
        }

        foreach (int n in HomeBook.Numbers)
        {
            var tab = Add(HomeBook.Name(n), () => ShowPage(n), n == HomeBook.At);
            if (n == HomeBook.At)
            {
                tab.Loaded += (_, _) => tab.BringIntoView();
                AutomationProperties.SetItemStatus(tab, Tr("선택됨", "Selected"));
            }
        }
        if (!HomeEditing) return;
        Add(Tr("새 쪽", "New page"), () => ChangePages(HomeBook.Add), false, G.Add);
        Add(Tr("쪽 이름 바꾸기", "Rename page"), StartPageName, false, G.Pen);
        if (HomeBook.At > 0)
            Add(Tr("쪽 빼기", "Remove page"), () => ChangePages(HomeBook.Close), false, G.Minus);
    }

    private void StartPageName()
    {
        if (pageStrip is null) return;
        var field = new TextBox
        {
            Text = HomeBook.Name(HomeBook.At),
            Padding = new Thickness(6, 3, 6, 3),
            FontSize = 13,
            Foreground = Theme.P.Text,
            Background = Theme.P.Btn,
            BorderBrush = Theme.P.Accent,
            MaxLength = 48,
            Width = Math.Min(PagesRoom, pageStrip.ActualWidth),
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        pageName = field;
        AutomationProperties.SetName(field, Tr("쪽 이름", "Page name"));
        pageStrip.Content = field;
        field.LostKeyboardFocus += (_, _) => EndPageName(false);
        field.Focus();
        field.SelectAll();
    }

    private void EndPageName(bool keep)
    {
        if (pageName is not { } field) return;
        tabsOf = null;
        pageName = null;
        if (keep) EditStep(null, () => HomeBook.Rename(field.Text));
        PageNames();
        if (keep) Refresh(true);
    }

    private void OfferPages(HomeChoices menu, EditedBlock block)
    {
        if (HomeBook.Count < 2) return;
        var pages = HomeBook.Numbers.Where(n => n != HomeBook.At && CanMove(block, HomeBook.Copy(n))).ToArray();
        if (pages.Length == 0) return;
        string title = Tr("다른 쪽으로 보내기", "Move to another page");
        menu.Row(G.Page, title, () =>
        {
            CloseBlockMenu();
            if (pages.Length == 1) MoveTo(block, pages[0]);
            else Choose(title, [.. pages.Select(n => new ActionItem
            {
                Glyph = G.Page, Title = HomeBook.Name(n), StayOpen = true, Run = () => MoveTo(block, n),
            })], BoxOf(block));
        }, pages.Length == 1 ? HomeBook.Name(pages[0]) : null, opens: pages.Length > 1);
    }

    private static bool CanMove(EditedBlock block, HomeState page) =>
        block.Keys.All(k => !page.Blocks.Exists(w => w.On && w.Identity == k) || Home.CanRepeat(Home.KindKey(k)));

    private void MoveTo(EditedBlock block, int n)
    {
        if (homeGrid.Sheet is not { } current) return;
        var page = HomeBook.Copy(n);
        if (!CanMove(block, page)) return;
        var rest = Removal(current, block.Keys, out string? part);
        var brought = block.Keys.Select(k => Home.Of(k)!.Copy()).ToArray();
        if (!Off(page, () =>
        {
            var sheet = new HomeSheet(Engine.Glance(page, out _), BodySize);
            foreach (var w in brought)
            {
                (w.Group, w.In, w.Shown) = (null, null, false);
                if (Home.Of(w.Identity) is { } found)
                {
                    if (found.On)
                    {
                        var copy = Home.CopyOf(w);
                        page.Blocks.Remove(copy);
                        w.Id = copy.Id;
                    }
                    else page.Blocks.Remove(found);
                }
                page.Blocks.Add(w);
            }
            var key = brought[0].Identity;
            var fit = sheet.Plan.Fit with { At = (id, wide) => id == key ? current.Fit.At(block.Key, wide) : sheet.Fit.At(id, wide) };
            if (sheet.Add(key, sheet.Plan, fit) is not { } home) return false;
            sheet.Keep(home);
            var place = Home.Of(key)!;
            int at = page.Blocks.IndexOf(place);
            foreach (var member in brought.Skip(1))
            {
                page.Blocks.Remove(member);
                page.Blocks.Insert(++at, member);
                (member.X, member.W, member.H, member.Own) = (place.X, place.W, place.H, place.Own);
                (member.Column, member.Span) = (place.Column, place.Span);
            }
            return true;
        })) return; // that page has no room for it: it stays on this one
        EditStep(block.Key, () =>
        {
            // Both pages are written as copies: nothing kept in one reaches HomeHistory.Plan.
            var kept = rest is null ? HomeHistory.Plan : current.Whole(rest).Kept;
            if (HomeBook.Move(n, page, () =>
            {
                foreach (string k in block.Keys) Home.Set(k, false);
                if (rest is not null) current.Keep(rest, separate: part);
            })) HomeHistory.Plan = kept;
        });
        Refresh(true);
    }

    internal void NewPageForQa() => ChangePages(HomeBook.Add);
    internal void ShowPageForQa(int n) => ShowPage(n);
    internal void MoveToForQa(string key, int n) => MoveTo(BlockOf(key)!, n);
}
