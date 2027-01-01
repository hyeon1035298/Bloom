using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.App;

/// The home: the blocks the user turned on, in their order.
internal sealed partial class Engine
{
    // These are display choices for this block. Neither the accounts nor the limits published to other views change.
    internal static List<UsageAccount> OnCard(HomeWidget widget, List<UsageAccount> accounts)
    {
        if (widget.HiddenAccounts is { Length: > 0 } hidden)
            accounts = accounts.FindAll(a => !hidden.Contains(a.Id));
        if (!widget.HideReset && !widget.HideOtherLimits) return accounts;
        return accounts.ConvertAll(a =>
        {
            var limits = a.Limits;
            if (widget.HideOtherLimits && limits.Count > 1)
            {
                var primary = limits.FindAll(l => l.Model is null && l.WindowMins != UsageLimit.SessionMins);
                limits = primary.Count > 0 ? primary : [limits[0]];
            }
            if (widget.HideReset) limits = limits.ConvertAll(l => l with { Resets = null });
            return a with { Limits = limits };
        });
    }

    internal void ChangeContent(HomeWidget widget)
    {
        var section = new Section(Home.Name(widget.Key)) { HomeKey = widget.Identity };
        switch (widget.Key)
        {
            case "heading": EditHeading(section, widget); break;
            case "picture": ChoosePicture(section); break;
            case "button": ChooseButton(section); break;
        }
    }

    /// What an account's display name is for, and what stands there without one (said by no recording).
    internal static string AccountNameHint(AiAccount a) => a.Email is { Length: > 0 } mail && !Demo.On
        ? Tr($"카드에 이메일 대신 보일 문구. 비우면 이메일 ({mail})", $"Text shown on card instead of email. Leave blank to show email ({mail})")
        : Tr("카드에 보일 문구", "Text shown on card");

    /// 홈 편집's 표시 이름 바꾸기: the account's own words in place of its e-mail (empty: the e-mail again).
    internal void RenameAccount(string id)
    {
        if (AiAccounts.Find(id) is not { } a) return; // a made-up QA card
        var f = new FormSpec { Title = Tr("AI 계정 표시 이름", "AI account display name") };
        f.Fields.Add(new FormField
        {
            Label = Tr("표시 이름", "Display Name"),
            Hint = AccountNameHint(a),
            Value = a.Alias ?? "",
            Optional = true,
            Check = v => (v.Trim(), null),
        });
        f.Done = form =>
        {
            Ui.HomeViews.Rename(a, form[0]);
            host.Window.Go(Mode.Root);
        };
        host.Window.StartForm(f);
    }

    /// Only local rows and snapshots for the hidden first layout. An actual opening always builds Root again:
    /// file history, T3 projects, player, etc. must not start work just because Bloom started.
    internal List<Section> InitialHome() => RootEmpty([], preparing: true);

    /// Only the visible face is drawn. A temporarily empty face does not hide the others.
    private void ShowLayers(List<HomeWidget> home, List<Section> sections)
    {
        foreach (var stack in home.Where(w => w.On && w.In is not null).GroupBy(w => w.In))
        {
            var members = stack.Where(w => sections.Exists(s => s.HomeKey == w.Identity && s.Renderable)).ToList();
            if (members.Count < 2) continue;
            var shown = members.Find(w => w.Shown) ?? members[0];
            var block = sections.Find(s => s.HomeKey == shown.Identity)!;
            block.LayerKeys = [.. members.Select(w => w.Identity)];
            block.TurnLayer = key => host.Window?.TurnLayer(key);
            block.Layers = sections.FindAll(s => Array.IndexOf(block.LayerKeys, s.HomeKey) >= 0);
            int first = sections.FindIndex(s => Array.IndexOf(block.LayerKeys, s.HomeKey) >= 0);
            sections.RemoveAll(s => Array.IndexOf(block.LayerKeys, s.HomeKey) >= 0);
            sections.Insert(first, block);
        }
    }

    /// What moves and renames the accounts of the AI usage block. A sample home only shows them.
    private Ui.UsageHand? Accounts => sampling ? null : host.Window?.Accounts;

    /// Lists supply the items for their largest size. Only after the layout is known are their visible rows built.
    private List<Section> RootEmpty(List<Section> sections, bool preparing = false)
    {
        var shown = new HashSet<string>();
        foreach (var e in Favorites.All()) shown.Add(e.Id); // favorites (and what sits in folders) are not "recent"
        foreach (var e in HiddenResults.Current.Items) shown.Add(e.Id); // hidden from the search: not suggested either
        var home = Home.Order();
        var sessions = home.Find(w => w.Key == "tokensessions" && w.On && !w.Collapsed && Features.Shows(w.Key));
        bool grid = Home.OnGrid;
        foreach (var saved in home)
        {
            var w = saved;
            if (Home.IsList(saved.Key) && saved.Key is not (Home.MostUsedKey or "tokensessions" or "tokenmodels" or Home.CommandsKey))
            {
                w = saved.Copy();
                w.Count = Home.CountMax;
            }
            if (!w.On || !Features.Shows(w.Key)) continue; // a block of a feature switched off in 설정 > 기능
            if (preparing && w is { Key: Home.SystemKey, Collapsed: false }) ReadSound(); // behind it, for the first opening
            if (preparing && w.Key is not ("usage" or "tokens" or "tokenchart" or "tokenmodels" or "tokensessions"
                or "timers" or "favorites" or Home.MostUsedKey or "clipboard" or "notes") && !Ui.LabHomeBlocks.Is(w.Key)) continue;
            int before = sections.Count;
            long start = Ui.SummonTrace.StartBlock();
            switch (w.Key)
            {
                case "usage" when preparing || sampling || AiUsage.Available:
                    if (!preparing && !glancing) AiUsage.FirstLook();
                    var accounts = OnCard(w, AccountsShown);
                    string? asked = AiUsage.Busy ? Tr("불러오는 중…", "Loading…") : AiUsage.Fetched is { } fetched ? Ago(fetched) : null;
                    var usage = new Section(Tr("AI 사용량", "AI Usage"), asked) { WidgetKey = Ui.HomeViews.UsageKey(accounts), Reload = () => _ = AiUsage.Refresh() };
                    Ui.UsageBlock.Fill(usage, Ui.HomeViews.Say(accounts), Ui.UsageLook.Now, () => host.OpenSettings("accounts"), Accounts);
                    sections.Add(usage);
                    break;
                case "usage" when Favorites.Has("cmd:ai"):
                    sections.Add(NoUsage());
                    break;
                case "tokens" or "tokenchart" or "tokenmodels" or "tokensessions":
                    sections.Add(TokenBlock([w], preparing, sessions));
                    break;
                case "timers":
                    sections.Add(TimersBlock(sampling ? TimersShown : [.. Timers.WithPaused], w));
                    break;
                case "favorites":
                    // a row of icons (Ctrl+1…9, ←→ inside it)
                    var favs = new Section(Tr("즐겨찾기", "Favorites")) { Strip = true };
                    foreach (var e in Favorites.Current.Items)
                        if (FromFavorite(e) is { } item) favs.Items.Add(item);
                    if (favs.Items.Count > 0) sections.Add(favs);
                    break;
                case Home.MostUsedKey:
                    var often = MostOpenedBlock(Home.Count(w));
                    if (often.Items.Count > 0) sections.Add(often);
                    break;
                case "clock" or "heading":
                    sections.Add(TimeBlock(w));
                    break;
                case "picture":
                    sections.Add(PictureBlock(w));
                    break;
                case "button":
                    sections.Add(BigButtonBlock(w));
                    break;
                case "ask":
                    sections.Add(AskBlock(w));
                    break;
                case "week":
                    sections.Add(WeekBlock(TimersShown));
                    break;
                case "recent":
                    var recent = new Section(Tr("최근 사용", "Recent Items"));
                    foreach (var (id, use) in Usage.Current.Items.OrderByDescending(kv => kv.Value.Last))
                    {
                        if (shown.Contains(id)) continue;
                        if (FromId(id) is not { } item) continue;
                        item.Subtitle = item.Accessory;
                        item.Accessory = use.Last is > 0 and <= 253402300799999L ? Ago(DateTimeOffset.FromUnixTimeMilliseconds(use.Last).LocalDateTime) : null;
                        recent.Items.Add(item);
                        shown.Add(id);
                        if (recent.Items.Count >= Ui.DayList.Limit) break;
                    }
                    if (recent.Items.Count > 0) sections.Add(recent);
                    break;
                case "recentfiles":
                    var files = new Section(Tr("최근 파일", "Recent Files"));
                    foreach (var f in RecentFiles.List().Where(f => !shown.Contains((f.Folder ? "folder:" : "file:") + f.Path.ToLowerInvariant())).Take(Ui.DayList.Limit)) files.Items.Add(FromRecent(f));
                    if (files.Items.Count > 0) sections.Add(files);
                    break;
                case "clipboard":
                    var clips = new Section(Tr("최근 복사", "Recently copied"));
                    foreach (var c in host.Clipboard.Items.OrderByDescending(c => c.Copied).Take(Ui.DayList.Limit))
                    {
                        var clip = FromClip(c);
                        (clip.Tip, clip.Subtitle) = (clip.Subtitle, null); // where it came from and its length: one looks for the words here
                        clips.Items.Add(clip);
                    }
                    if (clips.Items.Count > 0) sections.Add(clips);
                    break;
                case "threads":
                    var chats = ChatsBlock();
                    if (chats.Items.Count > 0) sections.Add(chats);
                    break;
                case "aiwork":
                    sections.Add(WorkBlock());
                    break;
                case "t3projects":
                    sections.Add(ProjectBlock(w));
                    break;
                case "notes":
                    sections.Add(NotesBlock(w));
                    break;
                case "player":
                    sections.Add(PlayerBlock(w));
                    break;
                case "boards":
                    sections.Add(BoardsBlock(w));
                    break;
                case Home.SystemKey:
                    sections.Add(SystemBlock(w));
                    break;
                case Home.CommandsKey:
                    var cmds = CommandsBlock(shown, 0);
                    if (cmds.Items.Count > 0) sections.Add(cmds);
                    break;
                case var lab when Ui.LabHomeBlocks.Is(lab):
                    sections.Add(LabBlock(w, preparing));
                    break;
                case var part when PcPart.OnHome(part) is not null:
                    sections.Add(PartsBlock([w]));
                    break;
            }
            Ui.SummonTrace.EndBlock(w.Key, start);
            if (sampling && w.Key is not ("clock" or "heading" or "picture")) Sample(w, sections, before);
            if (sections.Count == before) continue;
            var block = sections[^1];
            if (w.Key is "recent" or "recentfiles" or "clipboard" or "notes" or "boards" or "threads") ListOnHome(w.Key, block);
            block.HomeKey = w.Identity;
            block.HomeColumn = grid && w.W > 0 ? Math.Clamp(w.X, 0, HomeGrid.Tracks - 1) : w.Column ?? 0;
            block.HomeSpan = grid && w.W > 0 ? Math.Clamp(w.W, 1, HomeGrid.Tracks - block.HomeColumn) : Home.Span(w);
            block.HomeHeight = Home.Height(w);
            block.HomeApart = w.Apart;
            if (!w.Collapsed) continue;
            block.Title ??= Home.Name(w.Key);
            block.Collapsed = true;
            block.Items.Clear();
            block.Widget = null;
            block.Lay = null;
            block.Strip = false;
        }
        // A joined card uses the same blocks. Don't normalize and sort the entire home again for each part.
        List<HomeWidget> WidgetsOf(List<Section> run) => run.ConvertAll(s => home.Find(w => w.Identity == s.HomeKey)!);
        JoinBlocks(sections, run => Ui.HomeJoin.Group(run[0].HomeKey) switch
        {
            Home.FavoritesKey => IconsBlock(run[0], run[1]),
            Ui.HomeJoin.FadersGroup or Ui.HomeJoin.KeysGroup => PartsBlock(WidgetsOf(run)),
            _ => TokenBlock(WidgetsOf(run), preparing, sessions),
        });
        foreach (var section in sections)
        {
            if (home.Find(w => w.Identity == section.HomeKey) is { } w)
            {
                if (w.Head is HomeHead.Small or HomeHead.Large) section.Title ??= Home.Name(w.Key);
                section.Head = w.KnownHead ?? section.Head;
                section.Plate = w.Plate;
            }
            if (section.Strip) Ui.FavStrip.Bind(section, host.Window);
        }
        if (home.Exists(w => w.In is not null)) ShowLayers(home, sections);
        return sections;
    }
}
