using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Addons;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The tutorial's pages an update can bring back on their own (the add-ons, the task notices, the keys) and the last
/// page. The add-ons and the notices only fill Choices here: the last button applies them.
internal sealed partial class OnboardingWindow
{
    // ── the add-ons ─────────────────────────────────────────────────────────────────────────────
    private void AddonsPick(StackPanel page)
    {
        var c = Choices;
        page.Children.Add(TutorialParts.Header(Tr("애드온", "Add-ons"), Tr("Windows에 기능을 더합니다. 켠 것은 마칠 때 받습니다.", "Add features to Windows. Selected add-ons are downloaded when you finish."), NewTag));
        var grid = Under(new TileGrid(4, 8, 8), 18); // two rows hold eight, and the page does not scroll
        foreach (string id in c.AddonsListed)
        {
            if (AddonHub.All.FirstOrDefault(a => a.Id == id) is not { } addon) continue;
            // the catalog's own names are as long as they are: two lines rather than cut
            var tile = new PictureTile(AddonScene(id), AddonScenes, AddonName(addon), null, TileMark.Switch, c.Addons.Contains(id), nameLines: 2, switchUnder: true);
            void Say()
            {
                (tile.About, tile.AboutAccent) = AddonAbout(id, addon.On, c.Addons.Contains(id), addon.Catalog?.About(Code));
            }
            tile.Toggled += v =>
            {
                // nothing is switched here: the last button asks first, then turns them on
                if (v) c.Addons.Add(id);
                else c.Addons.Remove(id);
                Say();
            };
            Say();
            grid.Add(tile);
        }
        page.Children.Add(grid);
        if (!UpdateOnly) page.Children.Add(Under(TutorialParts.Note(Tr("설정에서 언제든 끌 수 있습니다.", "You can turn them off anytime in Settings.")), 14));
    }

    /// The add-ons' pictures: a tile's width of the four, and the height kept for them.
    private const double AddonWide = 132, AddonScenes = 66;

    /// An add-on's picture made as small as its tile.
    private FrameworkElement AddonScene(string id)
    {
        if (AddonArt.Tile(id, frozen: env.Still) is not { } art) return Plain(G.Plug);
        double scale = AddonWide / art.Width;
        art.LayoutTransform = new ScaleTransform(scale, scale);
        art.VerticalAlignment = VerticalAlignment.Top;
        return new Grid { Children = { art } };
    }

    private static string AddonName(Addon a) =>
        a.Id == AddonProtocol.Id ? Tr("작업표시줄", "Taskbar") : a.Catalog?.Title(Code) ?? AddonConsent.Describe(a).Name;

    /// The line under an add-on's name, and whether it is said in the accent: that it is on already while it stays
    /// picked, else what it does (the tutorial's short wording for the add-ons it knows, the catalog's for the rest).
    internal static (string Text, bool Accent) AddonAbout(string id, bool onNow, bool picked, string? catalog)
    {
        if (onNow && picked) return (Tr("켜져 있음", "Turned on"), true);
        return (id switch
        {
            AddonProtocol.Id => Tr("가운데 알약 모양", "Centered pill style"),
            TutorialChoices.RunCard => Tr("Claude Code 진행", "Claude Code progress"),
            "memory-clean" => Tr("시계 옆에서 비우기", "Clean right by the clock"),
            "brightness" => Tr("모니터마다 밝기", "Per-monitor brightness"),
            "keep-awake" => Tr("PC가 잠들지 않게", "Keep PC awake"),
            "alt-tab-per-monitor" => Tr("마우스 있는 화면만", "Only screen with cursor"),
            _ => catalog ?? "",
        }, false);
    }

    /// A plain icon in the middle of a tile, where there is no picture for it.
    private static FrameworkElement Plain(char glyph, double size = 34)
    {
        var icon = Icons.Tile(glyph, false, size);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.VerticalAlignment = VerticalAlignment.Center;
        var g = new Grid();
        g.Children.Add(icon);
        return g;
    }

    // ── the task notices ────────────────────────────────────────────────────────────────────────
    private void Notify(StackPanel page)
    {
        var c = Choices;
        c.Settle(env);
        // the click's two places need the taskbar add-on and an AI its panel can open
        bool showClick = c.Taskbar && (env.Claude || env.Codex);
        var body = new StackPanel();
        var master = new Switch(c.Notices);
        void Dim()
        {
            // with the notices off nothing under the header applies, and nothing there takes the keyboard
            body.Opacity = c.Notices ? 1 : 0.45;
            body.IsHitTestVisible = body.IsEnabled = c.Notices;
        }
        void Flip()
        {
            c.Notices = master.On = !master.On;
            Dim();
        }
        string title = Tr("작업 알림", "Task Notifications");
        TutorialParts.Focusable(master, Flip, Radii.Grown(master.CornerRadius, 2));
        master.Bind(title, Flip);
        page.Children.Add(TutorialParts.Header(title,
            Tr("Claude Code와 Codex가 일을 마치거나 승인을 기다리면 카드로 알립니다.", "Notifies you with a card when Claude Code or Codex finishes work or waits for approval."), NewTag, master));
        page.Children.Add(body);
        Dim();

        double rowGap = 12; // the first row under the picture; the ones after it sit closer
        void Row(TutorialScene picture, string title, string sub, bool on, Action<bool> set)
        {
            body.Children.Add(Under(ThumbRow.Switched(TutorialArt.For(picture, 64, 38), title, sub, on, set), rowGap));
            rowGap = 6;
        }
        void Approve() => Row(TutorialScene.ThumbApprove, Tr("카드에서 승인하고 답하기", "Approve and reply from cards"),
            Tr("켜면 Claude Code 설정 파일에 Bloom을 넣습니다. 끄면 뺍니다", "Adds Bloom to the Claude Code config file when turned on, and removes it when turned off"), c.Approve, c.SetApprove);
        void Windows() => Row(TutorialScene.ThumbWindows, Tr("Windows 알림도 카드로", "Show Windows notifications as cards"),
            Tr("다른 앱 알림도 같은 카드로 받습니다", "Receive notifications from other apps as the same cards"), c.Windows, v => c.Windows = v);
        void T3() => Row(TutorialScene.ThumbT3, Tr("T3 Code 연결", "T3 Code Connection"),
            Tr("카드와 AI 채팅에서 T3 Code 작업에 답하고 멈춥니다", "Reply to and stop T3 Code tasks from cards and AI Chat"), c.T3Link, v => c.T3Link = v);

        if (showClick)
        {
            var label = TutorialParts.Label(Tr("카드를 누르면", "When card is clicked"));
            body.Children.Add(Under(label, 14));
            double scene = UpdateOnly ? 64 : 80; // the tag over the title takes the room
            var grid = new TileGrid(2, 10, 0);
            grid.Add(new PictureTile(TutorialArt.For(TutorialScene.NotifyToApp, 271, scene), scene, Tr("앱으로 이동", "Go to app"),
                env.T3 ? Tr("작업하던 창이나 T3 Code로", "To your working window or T3 Code") : Tr("작업하던 창으로", "To your working window"), TileMark.Pick, c.Click != "taskbar"));
            grid.Add(new PictureTile(TutorialArt.For(TutorialScene.NotifyToTaskbar, 271, scene), scene, Tr("작업표시줄 AI 패널", "Taskbar AI panel"),
                Tr("작업표시줄에서 대화를 엽니다", "Opens the chat from the taskbar"), TileMark.Pick, c.Click == "taskbar"));
            grid.PickOne(i => c.Click = i == 1 ? "taskbar" : "app");
            body.Children.Add(grid);
            rowGap = 10;
            if (env.Claude) Approve();
            Windows();
            if (env.T3) T3();
            return;
        }
        // no choice of where a click goes: the cards themselves are the picture
        var cards = new Grid { Width = PageWidth, Height = 156 };
        var art = TutorialArt.For(TutorialScene.NotifyCards, PageWidth, 156);
        art.Clip = SmoothBorder.Shape(new Rect(0, 0, PageWidth, 156), Radii.Raised);
        cards.Children.Add(art);
        cards.Children.Add(new SmoothBorder { CornerRadius = Radii.Raised, BorderBrush = Theme.P.CardLine, BorderThickness = new Thickness(1), IsHitTestVisible = false });
        body.Children.Add(Under(cards, 18));
        if (env.Claude) Approve();
        if (c.Taskbar) Windows(); // Windows' notices are read through the taskbar add-on
        if (env.T3) T3();
        body.Children.Add(Under(TutorialParts.Note(env.T3
            ? Tr("카드를 누르면 작업하던 창이나 T3 Code로 갑니다.", "Click a card to go to your working window or T3 Code.")
            : Tr("카드를 누르면 작업하던 창으로 갑니다.", "Click a card to go to your working window.")), 14));
    }

    // ── the keys ────────────────────────────────────────────────────────────────────────────────
    private void KeysToKnow(StackPanel page)
    {
        page.Children.Add(TutorialParts.Header(Tr("알아 두면 편한 키", "Handy Keys to Know"), Tr("이것만 알면 거의 다 됩니다.", "These few keys cover almost everything."), NewTag));
        page.Children.Add(Under(KeyTiles(KeyColumns * 2), 18));
    }

    private const int KeyColumns = 3;

    /// A requested shortcut may belong to another app. The words and the picture must name the same way in.
    internal static TutorialArtData? OpeningKeys(Settings s, bool hooked, string altStatus)
    {
        bool win = s.WinKey && hooked, alt = s.AltSpace && altStatus == "ok";
        return win || alt ? new TutorialArtData(WinKey: win, AltSpace: alt) : null;
    }

    private TutorialArtData? OpenKeys => env.Still || Demo.On
        ? OpeningKeys(Settings.Current, true, "ok") : OpeningKeys(Settings.Current, host.WinKeyActive, host.AltSpaceStatus);

    /// The keys that take one through Bloom, the first `most` of them. The caps are the user's own combinations; one that
    /// is switched off has no tile.
    private TileGrid KeyTiles(int most)
    {
        var s = Settings.Current;
        var grid = new TileGrid(KeyColumns, 9, 9);
        void Tile(TutorialScene picture, string name, TutorialArtData? data = null)
        {
            if (grid.Children.Count < most) grid.Add(new PictureTile(TutorialArt.For(picture, 178, 112, data), 112, name, nameLines: 2));
        }
        void Combo(TutorialScene picture, string name, string key, string combo)
        {
            if (combo != "off" && (env.Still || Demo.On || host.Shortcuts?.Status(key) == "ok"))
                Tile(picture, name, new TutorialArtData(Names: Hotkeys.Parts(combo)));
        }
        if (OpenKeys is { } opening) Tile(TutorialScene.KeyOpen, Tr("열고 적기", "Open and type"), opening);
        if (env.AnyProvider) Tile(TutorialScene.KeyTab, Tr("적은 말을 AI에게 묻기", "Ask AI what you typed"));
        Tile(TutorialScene.KeyMore, Tr("더보기", "More"));
        Combo(TutorialScene.KeyLens, "Bloom Lens", "lens", s.LensHotkey);
        Combo(TutorialScene.KeyClipboard, Tr("클립보드와 상용구", "Clipboard & Snippets"), "clipboard", s.ClipHotkey);
        Tile(TutorialScene.KeyHelp, Tr("적을 수 있는 말", "What you can type"));
        return grid;
    }

    // ── the last page ───────────────────────────────────────────────────────────────────────────
    private void Done(StackPanel page)
    {
        var opening = OpenKeys;
        page.Children.Add(TutorialParts.Header(Tr("준비됐습니다", "You're All Set"),
            opening is { WinKey: true } ? Tr("Win 키를 눌러 바로 써 보세요.", "Press the Win key to try it right now.")
            : opening is { AltSpace: true } ? Tr("Alt + Space를 눌러 바로 써 보세요.", "Press Alt + Space to try it right now.")
            : Tr("트레이 아이콘을 눌러 열 수 있습니다.", "You can open it by clicking the tray icon.")));
        double gap = 18;
        foreach (var tool in setup.Tools.Where(Open))
        {
            page.Children.Add(Under(new SetupRow(host, setup, tool.Kind, SetupPlace.Brief), gap));
            gap = 6;
        }
        // beside the tools there is room for one row
        page.Children.Add(Under(KeyTiles(gap < 18 ? KeyColumns : KeyColumns * 2), 18));
        // the finish asks only about an add-on not confirmed before (or the AI panel): ones confirmed earlier just go on
        if (PlanForQa() is { Consent: true, TurnOn.Count: > 0 and var k })
            page.Children.Add(Under(TutorialParts.Note(k == 1
                ? Tr("Bloom을 열기 전에 애드온 1개를 받을지 확인합니다.", "Before Bloom opens, it asks once about downloading 1 add-on.")
                : Tr($"Bloom을 열기 전에 애드온 {k}개를 받을지 확인합니다.", $"Before Bloom opens, it asks once about downloading {k} add-ons.")), 14));
        var link = TutorialParts.Link(Tr("Bloom 설정 열기", "Open Bloom Settings"), () => host.OpenSettings("general"));
        var note = TutorialParts.Note(Tr("이 안내는 Bloom에서 ‘둘러보기’를 적으면 다시 볼 수 있습니다.", "You can view this guide again by typing ‘Tour’ in Bloom."));
        page.Children.Add(Under(new Beside(link, note), 14));

        // a tool on its way, one that waits for the user, one ticked but not started, one the AI chat could change to
        bool Open(SetupTool t) => t.State is SetupState.Installing or SetupState.SigningIn or SetupState.NeedsSignIn or SetupState.Failed
            || t.State == SetupState.Missing && toInstall.Contains(t.Kind) || host.OffersChat(t);
    }

    /// A link with a note beside it on one line; a note too long for the rest of the line goes under the link, whole.
    private sealed class Beside : Panel
    {
        private const double Gap = 16, Under = 8;
        private readonly FrameworkElement lead, rest;
        private bool stacked;

        public Beside(FrameworkElement lead, FrameworkElement rest)
        {
            (this.lead, this.rest) = (lead, rest);
            Children.Add(lead);
            Children.Add(rest);
        }

        protected override Size MeasureOverride(Size available)
        {
            var open = new Size(double.PositiveInfinity, double.PositiveInfinity);
            lead.Measure(open);
            rest.Measure(open);
            double line = lead.DesiredSize.Width + Gap + rest.DesiredSize.Width;
            stacked = !double.IsInfinity(available.Width) && line > available.Width + 0.5;
            if (!stacked) return new Size(line, Math.Max(lead.DesiredSize.Height, rest.DesiredSize.Height));
            rest.Measure(new Size(available.Width, double.PositiveInfinity));
            return new Size(available.Width, lead.DesiredSize.Height + Under + rest.DesiredSize.Height);
        }

        protected override Size ArrangeOverride(Size final)
        {
            double lh = lead.DesiredSize.Height, rh = rest.DesiredSize.Height;
            if (stacked)
            {
                lead.Arrange(new Rect(0, 0, lead.DesiredSize.Width, lh));
                rest.Arrange(new Rect(0, lh + Under, final.Width, rh));
                return final;
            }
            double h = Math.Max(lh, rh);
            lead.Arrange(new Rect(0, Math.Round((h - lh) / 2), lead.DesiredSize.Width, lh));
            rest.Arrange(new Rect(lead.DesiredSize.Width + Gap, Math.Round((h - rh) / 2), rest.DesiredSize.Width, rh));
            return final;
        }
    }
}
