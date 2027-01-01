using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// What can be chosen for a block of the edited home, in its menu or on 홈 편집's panel. Each press changes the home itself
/// and may be undone.
internal sealed partial class Launcher
{
    private static string FaceName(HomeSurface face) => face switch
    {
        HomeSurface.Card => Tr("카드", "Card"),
        HomeSurface.Clear => Tr("투명", "Transparent"),
        _ => Tr("색", "Tint"),
    };

    private static string HeadName(HomeHead head) => head switch
    {
        HomeHead.None => Tr("없음", "None"),
        HomeHead.Small => Tr("작게", "Small"),
        _ => Tr("크게", "Large"),
    };

    /// The choices of `block` put into `menu`. `apply` makes a change and has the choices shown as they are after it, where
    /// they are of the same block still (`again`).
    private void BlockChoices(HomeChoices menu, EditedBlock block, Action<Action, bool> apply)
    {
        string key = block.Key;
        if (homeGrid.Sheet is not { Plan: var plan } sheet || !plan.Boxes.TryGetValue(key, out var at) || Home.Of(key) is not { } widget) return;
        int count = AiUsage.Accounts.Count(a => widget.HiddenAccounts?.Contains(a.Id) != true);
        var (wide, high) = HomeSizes.Whole(at);
        menu.Head(NameOf(block.Keys), key == UsageKey
            ? Tr($"{wide}칸, 계정 {count}개", $"{wide} tracks, {count} accounts")
            : Tr($"{wide}칸, {high}줄", $"{wide} tracks, {high} rows"));

        void Apply(Action change, bool again = true) => apply(change, again);

        void Set(Action<HomeWidget> change, bool plate = false) => Apply(() => Edit(block.Keys, () =>
        {
            foreach (string k in plate ? sheet.Members(key).SelectMany(KeysOf) : block.Keys)
                if (Home.Of(k) is { } w) change(w);
            Settings.Save();
        }));

        if (key == UsageKey && !block.Folded)
        {
            var now = UsageShapes.Now;
            menu.Title(Tr("모양", "Style"));
            menu.Pick(UsageShapes.All, now, UsageShapes.Name, shape =>
            {
                if (shape != now) Apply(() => Edit([key], () => UsageShapes.Set(shape), () => UsageShapes.Set(now)));
            }, (shape, on) => AddonPictures.Shape(shape)(on), separate: true);
            if (count > 1)
            {
                var layout = UsageLayouts.Now;
                menu.Title(Tr("배치", "Layout"));
                menu.Pick(UsageLayouts.All, layout, UsageLayouts.Name, to =>
                {
                    if (to != layout) Apply(() => Edit([key], () => UsageLayouts.Set(to), () => UsageLayouts.Set(layout)));
                }, (to, on) => AddonPictures.Layout(to)(on), separate: true);
            }
        }
        if (!block.Folded && HomeSizes.Of(sheet, key) is { Count: > 1 } sizes)
        {
            menu.Title(Tr("크기", "Size"));
            menu.Pick(sizes, sizes.Find(s => s.Home == sheet.Seen)!, size => $"{size.Wide} × {size.High}",
                size => Apply(() => ChangeHome(sheet, key, size.Home)), (size, on) => SizePicture(size.Wide, size.High, on), separate: true);
        }

        menu.Title(Tr("판", "Plate"));
        menu.Pick(Enum.GetValues<HomeSurface>(), sheet.Surface(key), FaceName, face => Set(w => w.Plate = face, plate: true));
        if (!block.Folded)
        {
            menu.Title(Tr("제목", "Heading"));
            menu.Pick(Enum.GetValues<HomeHead>(), sheet.Head(key), HeadName, head => Set(w => w.Head = head));
        }

        if (key == UsageKey && !block.Folded)
        {
            menu.Part();
            if (AiUsage.Accounts.Count > 1) AccountChoices(menu, block, widget, count);
            menu.Switch(G.Clock, Tr("초기화 시각", "Reset time"), !widget.HideReset, () => Set(w => w.HideReset = !w.HideReset));
            menu.Switch(G.Speed, Tr("5시간과 모델별 한도", "5-hour and per-model limits"), !widget.HideOtherLimits,
                () => Set(w => w.HideOtherLimits = !w.HideOtherLimits));
            if (!widget.HideOtherLimits && UsageShapes.Now == UsageShape.Gauge)
            {
                bool every = Settings.Current.UsageEveryLimit;
                menu.Switch(G.Sliders, Tr("한도별 게이지", "Gauge for each limit"), every, () => Apply(() => Edit([key], () => UsageLayouts.SetEvery(!every), () => UsageLayouts.SetEvery(every))));
            }
        }
        if (key == CommandsKey || block.Keys.Contains(Home.MostUsedKey) || widget.Key is "heading" or "button" or "picture")
        {
            menu.Part();
            if (key == CommandsKey) menu.Row(G.Sliders, Tr("명령 고르기", "Choose Commands"), () => Apply(() => PickCommands(), false), opens: true);
            if (block.Keys.Contains(Home.MostUsedKey)) menu.Item(CountTool());
            BlockContent(menu, widget);
        }
        menu.Part();
        menu.Row(block.Folded ? G.Down : G.Up, block.Folded ? Tr("펼치기", "Expand") : Tr("접기", "Collapse"),
            () => Apply(() => FoldBlocks(block.Keys, !block.Folded), false));
        if (plan.Root!.Find(key)!.Own) menu.Row(G.Restart, Tr("원래 크기", "Reset Size"), () => Apply(() => ResetSize(key)));
        if (Home.CanRepeat(widget.Key))
            menu.Row(G.Copy, Tr("복제", "Duplicate"), () => Apply(() => Duplicate(sheet, widget), false));
        LayerOptions(menu, block, sheet);
        GroupChoices(menu, block, sheet);
        OfferPages(menu, block);
        if (block.Keys.Count > 1)
            foreach (string part in block.Keys)
                menu.Row(G.Several, Home.Name(part), () => Apply(() => Separate(sheet, block, part), false), Tr("나누기", "Split"));
        menu.Row(G.Minus, Tr("홈에서 빼기", "Remove from Home"), () => Apply(() => TakeOff(block.Keys), false), nameof(Key.Delete));
    }

    /// Which accounts the usage block shows; on the panel their names and order too, which its cards have tools of their own
    /// for otherwise (AccountTools).
    private void AccountChoices(HomeChoices menu, EditedBlock block, HomeWidget widget, int shown)
    {
        string key = block.Key, title = Tr("보여 줄 계정", "Accounts shown");
        var all = AiUsage.Accounts;
        menu.Row(G.Several, title, () =>
        {
            CloseBlockMenu();
            Choose(title, [.. HomeViews.Say(all).Select(account =>
            {
                bool hidden = widget.HiddenAccounts?.Contains(account.Id) == true;
                return new ActionItem
                {
                    Title = account.Title, Note = account.Who ?? account.Plan, Glyph = hidden ? G.Add : G.Check,
                    StayOpen = true,
                    Run = () => Edit([key], () =>
                    {
                        if (Home.Of(key) is not { } saved) return;
                        var ids = (saved.HiddenAccounts ?? []).ToHashSet();
                        if (!ids.Remove(account.Id) && shown > 1) ids.Add(account.Id);
                        saved.HiddenAccounts = ids.Count == 0 ? null : [.. ids];
                        Settings.Save();
                    }),
                };
            })], BoxOf(block));
        }, shown == all.Count ? Tr($"{shown}개 모두", $"All {shown}") : $"{shown} / {all.Count}", opens: true);
        if (panel is null) return;
        List<ActionItem> Each(Func<UsageAccount, bool> offered, char glyph, Action<UsageAccount, string> run) =>
            [.. HomeViews.Say(all).Zip(all).Where(pair => offered(pair.Second)).Select(pair => new ActionItem
            {
                Title = pair.First.Title, Note = pair.First.Who ?? pair.First.Plan, Glyph = glyph, StayOpen = true,
                Run = () => run(pair.Second, pair.First.Title),
            })];
        if (Each(HomeViews.Named, G.Pen, (account, _) => Engine.RenameAccount(account.Id)) is { Count: > 0 } names)
        {
            string rename = Tr("표시 이름 바꾸기", "Change display name");
            menu.Row(G.Pen, rename, () => Choose(rename, names, BoxOf(block)), opens: true);
        }
        List<ActionItem> Moves(UsageAccount account) => HomeViews.MovesOf(account, all, () => Refresh(true));
        if (Each(account => Moves(account).Count > 0, G.Several, (account, title) => Choose(title, Moves(account), BoxOf(block))) is { Count: > 0 } places)
        {
            string order = Tr("계정 순서", "Account order");
            menu.Row(G.Sort, order, () => Choose(order, places, BoxOf(block)), opens: true);
        }
    }

    // ── all of them ─────────────────────────────────────────────────────────────────────────────

    /// A line of words between the blocks: it has no plate and no title of its own.
    private static bool IsWords(string kind) => kind == "heading";

    /// What there is to choose for the whole home: every block's plate and title at once, how clear the cards are, and the
    /// gaps closed.
    private void HomeWide(HomeChoices menu)
    {
        if (homeGrid.Sheet is not { } sheet) return;
        List<string> keys = [.. editedBlocks.SelectMany(b => b.Keys.Take(1)).Where(k => !IsWords(Home.KindKey(k)))];
        List<string> titled = [.. keys.Where(k => HasTitle(Home.KindKey(k)))];
        menu.Title(Tr("모든 블록의 판", "Plate of every block"));
        menu.Pick([.. Enum.GetValues<HomeSurface>().Cast<HomeSurface?>()], Common(keys, sheet.Surface), face => FaceName(face!.Value),
            face => EveryBlock(w => !IsWords(w.Key), w => w.Plate = face!.Value));
        if (Theme.Acrylic && !Theme.P.ContrastTheme)
        {
            menu.Title(Tr("카드 투명도", "Card transparency"));
            CardLevel(menu);
            menu.Note(Tr("글자가 읽히는 선에서 멈춥니다", "Stops where the text can still be read"));
        }
        menu.Title(Tr("모든 블록의 제목", "Heading of every block"));
        menu.Pick([.. Enum.GetValues<HomeHead>().Cast<HomeHead?>()], Common(titled, sheet.Head), head => HeadName(head!.Value),
            head => EveryBlock(w => HasTitle(w.Key), w => w.Head = head!.Value));
        menu.Note(Tr("블록마다 다르면 아무것도 고르지 않은 상태로 보입니다. 하나만 바꾸려면 그 블록을 누르세요", "Nothing is selected when blocks differ. To change just one, click that block"));
        menu.Part();
        if (TidyPage() is not null) menu.Row(G.Sort, Tr("정돈", "Tidy up"), Tidy, Tr("빈틈 없이 다시 맞추기", "Close the gaps"));
        else menu.Note(Tr("빈틈이 없습니다", "There are no gaps to close"));

        static T? Common<T>(List<string> of, Func<string, T> says) where T : struct =>
            of.Select(says).Distinct().ToList() is [var only] ? only : null;
        static bool HasTitle(string kind) => !IsWords(kind) && kind is not ("clock" or "picture" or "button");
    }

    /// `change` made to every block of the page `which` names, as one step.
    private void EveryBlock(Predicate<HomeWidget> which, Action<HomeWidget> change)
    {
        EditStep(null, () =>
        {
            foreach (var w in Home.Order())
                if (w.On && which(w)) change(w);
            Settings.Save();
        });
        Refresh(true);
    }

    /// The cards follow it while it is dragged; let go it is a step. At the mark they are as the style has them.
    private void CardLevel(HomeChoices menu)
    {
        var (own, most) = Theme.P.CardClear;
        int? was = Settings.Current.CardTransparency;
        menu.Level(Tr("카드 투명도", "Card transparency"), Math.Min(was ?? own, most), most, own, v => Clear(v == own ? null : v), v =>
        {
            int? now = v == own ? null : v, before = was;
            if (now == before) return;
            was = now;
            EditStep(null, () => Keep(now), () => Keep(before));
            UpdateChrome();
        });

        static void Clear(int? to)
        {
            Settings.Current.CardTransparency = to;
            Theme.P.FollowGlass();
        }
        static void Keep(int? to)
        {
            Clear(to);
            Settings.Save();
        }
    }

    private static FrameworkElement SizePicture(int wide, int high, bool on) => new SmoothBorder
    {
        Width = Math.Min(48, wide * 6.6),
        Height = Math.Min(34, high * 2.75),
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Bottom,
        CornerRadius = new CornerRadius(3),
        Background = on ? Theme.P.Accent : Theme.P.Btn,
        BorderBrush = on ? Theme.P.Accent : Theme.P.Track,
        BorderThickness = new Thickness(1),
    };
}
