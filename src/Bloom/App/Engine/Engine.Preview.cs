using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;
using Bloom.Ai;
using Bloom.Browser;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// What the launcher shows beside the chosen result of a typed search, per kind of result. Everything comes from what the
/// app holds in memory already: it is made on the UI thread, a moment after the row was chosen. What has to be read first
/// follows (ResultPreview.Coming).
internal sealed partial class Engine
{
    /// The buttons under a preview, as many as fit in a line.
    private const int StepsShown = 3;

    /// How much of the last answer of a chat a question goes on with.
    private const int AnswerShown = 600;

    /// Longer texts are cut here: a preview is looked over, not read through.
    private const int WordsShown = 4000;

    /// `typed`: the line the results are for, which the rows of 다른 곳에서 찾기 ask with.
    internal ResultPreview Preview(ResultItem item, string typed)
    {
        var p = new ResultPreview { Icon = item.Icon, Title = item.Title, About = item.Subtitle };
        // an app has its own few (AppPreview): all of its 더보기 asks the disk and the registry how to uninstall it
        // an answer's other ways to be copied have no keys
        if (item.Data is not AppEntry && item.MoreActions?.Invoke() is { } more) p.Steps = more.Where(a => a.Keys is not null || item.Kind == ItemKind.Calc).Take(StepsShown).ToList();
        switch (item.Data)
        {
            case SysEntry { Kind: "cmd" } command:
                CommandPreview(p, command, item);
                return p;
            case SysEntry system:
                WindowsPreview(p, system);
                return p;
            case AppEntry app:
                AppPreview(p, app, item);
                return p;
            case SettingsCatalog.Line line:
                SettingPreview(p, line);
                return p;
            case Note note:
                p.About = Tr($"{ToolUi.Ago(note.UpdatedAt)} 수정", $"Edited {ToolUi.Ago(note.UpdatedAt)}");
                p.Text = Cut(NoteBody(note));
                return p;
            case OpenWindow window:
                p.About = window.App;
                p.Windows.Add(item);
                p.FactsLast = true;
                p.Fact(Tr("상태", "Status"), window.Minimized ? Tr("최소화됨", "Minimized") : null);
                return p;
            case Quicklink link:
                p.About = Tr("사이트 바로 가기", "Site Shortcuts");
                p.Fact(Tr("단축어", "Keyword"), link.Keyword);
                Opens(p, item.Id);
                p.Fact(Tr("주소", "URL"), link.Url);
                SameSite(p, link.Plain);
                return p;
            case Bookmark mark:
                p.About = Quicklinks.HostOf(mark.Url);
                p.Fact(Tr("북마크 폴더", "Bookmark folder"), mark.Folder);
                Opens(p, item.Id);
                p.Fact(Tr("주소", "URL"), mark.Url);
                SameSite(p, mark.Url);
                return p;
            case TimerAsk ask:
                TimerPreview(p, ask);
                return p;
            case UserCommand own:
                p.About = KindName(own.Kind);
                p.Code = own.Kind != "snippet";
                p.Text = Cut(p.Code ? own.Body : UserCommands.SnippetText(own.Body));
                p.Fact(Tr("단축어", "Keyword"), own.Keyword);
                return p;
        }
        switch (item.Id)
        {
            case AskId or AskNewId:
                AskPreview(p, typed, item.Id == AskId ? host.TabThread : null);
                return p;
            case WebId:
                p.Lead = Asked(typed);
                if (Features.On("quicklinks"))
                    Put(p, Tr("다른 사이트에서 찾기", "Search Other Sites"), Quicklinks.Current.Items.Where(l => l.TakesQuery && !Web.IsEngine(l.Plain)).Take(InsideRows).Select(l => OnSite(l, typed)));
                return p;
            case FindFilesId:
                p.Lead = Asked(typed);
                p.Words = CommandAbout.Of("cmd:files");
                return p;
        }
        if (item.Kind == ItemKind.Calc)
        {
            p.Title = item.CalcCaption ?? (item.Id == DateId ? Tr("날짜와 시간", "Date and time") : Tr("계산기", "Calculator"));
            p.About = null;
            p.Lead = new PreviewLead { Text = item.CalcValue, Above = item.CalcExpr, Below = item.CalcDetail, Answer = true };
        }
        else if (item is { Kind: ItemKind.Toggle, Accessory: { Length: > 0 } state }) p.Lead = new PreviewLead { Text = state, Above = Tr("지금", "Now"), Answer = true };
        else if (item is { Kind: ItemKind.Url, Data: string url })
        {
            p.Fact(Tr("주소", "URL"), url).About = item.Accessory; // its line says what the button does
            Opens(p, item.Id);
            SameSite(p, url);
        }
        else if (item.Icon.Area is not null) p.Lead = new PreviewLead { Icon = item.Icon }; // where a layout puts the window
        else if (item.Icon.Fill is not null && item.Detail?.Invoke() is { Fill: { } fill } colour) ColourPreview(p, fill, colour);
        return p;
    }

    /// A page of Windows' settings, one of its tools, or a place that is no folder of the disk: which page a setting stands
    /// on with what else can be set there, or the file a tool is.
    private void WindowsPreview(ResultPreview p, SysEntry system)
    {
        if (system.Kind == "setting" && system.Id.StartsWith(WindowsSettings.IdStart, StringComparison.Ordinal) && system.Icon is null)
        {
            string all = Tr("Windows 설정", "Windows Settings");
            if (p.About != all) p.Fact(Tr("위치", "Location"), p.About).About = all;
        }
        if (system.Kind == "tool") p.Fact(Tr("파일", "File"), system.Target);
        p.Fact(Tr("마지막 사용", "Last used"), LastUsed(system.Id, brief: true));
        Put(p, Tr("이 화면의 다른 설정", "Also on This Page"), WindowsSettings.Beside(system).Take(InsideRows).Select(other =>
        {
            var row = FromSys(other);
            (row.Icon, row.Subtitle, row.Accessory) = (IconSpec.None, null, null); // all of one page
            return row;
        }));
    }

    /// The browser an address opens in, and when it was last opened from here.
    private static void Opens(ResultPreview p, string id) =>
        p.Fact(Tr("브라우저", "Browser"), Web.BrowserName).Fact(Tr("마지막 사용", "Last used"), LastUsed(id, brief: true));

    /// The bookmarks of the site `url` is on, itself aside.
    private void SameSite(ResultPreview p, string url)
    {
        if (!Features.On("bookmarks") || Web.HostOf(url) is not { } site) return;
        Put(p, Tr("이 사이트의 북마크", "Bookmarks on This Site"), BookmarksOn(Bookmarks.All(), site, url).Take(InsideRows).Select(b =>
        {
            var row = FromBookmark(b);
            (row.Subtitle, row.Accessory) = (b.Folder.Length > 0 ? b.Folder : null, null);
            return row;
        }));
    }

    /// Look for the name as text first so only likely addresses need parsing. A longer host or a link in a query
    /// can have the same text without belonging to the site.
    internal static IEnumerable<Bookmark> BookmarksOn(IEnumerable<Bookmark> all, string site, string except) =>
        all.Where(b => b.Url != except && b.Url.Contains(site, StringComparison.OrdinalIgnoreCase) && Web.HostOf(b.Url) == site);

    /// A site asked for the words typed, under its own name: they stand large over it. With its keyword, which asks it
    /// from the search line at once.
    private ResultItem OnSite(Quicklink site, string typed)
    {
        var row = FromQuicklink(site, typed);
        (row.Title, row.Accessory, row.Keyword) = (site.Name, null, site.Keyword);
        return row;
    }

    /// One of Bloom's settings: where it is, what it is set to now, and the settings page's own words about it.
    private void SettingPreview(ResultPreview p, SettingsCatalog.Line line)
    {
        p.About = Tr("설정", "Settings") + " › " + line.Where;
        // read again: a setting kept outside Bloom's own file can have moved since the lines were collected
        if (line.Needs is { } needs) p.Fact(Tr("상태", "Status"), needs); // what it is set to does nothing until then
        else if (SettingsCatalog.Now(host, line).Value is { Length: > 0 } value) p.Lead = new PreviewLead { Text = value, Above = Tr("현재 설정", "Current setting"), Answer = true };
        if (line.Sub.Length > 0 && line.Sub != line.Title) p.Words = line.Sub;
    }

    /// A typed timer or reminder: its words, and large the length or the moment that was read, to be checked at a glance.
    private static void TimerPreview(ResultPreview p, TimerAsk ask)
    {
        p.Lead = new PreviewLead { Text = ask.Length is { } length ? Timers.DurationText(length) : Timers.WhenText(ask.Due), Answer = true };
        if (ask.Passed) return;
        p.Lead.Below = p.About;
        p.Title = ask.Label;
        p.About = ask.Kind == "timer" ? Tr("타이머", "Timer") : Tr("알림", "Reminder");
        if (p.About == p.Title) p.About = null; // it was given no words
    }

    /// The question large, and the chat it goes to: a new one, or the last with the end of what was said there.
    private void AskPreview(ResultPreview p, string typed, ChatThread? continued)
    {
        string model = continued?.Model ?? AiModels.DefaultModel();
        p.About = AiModels.Maker(model);
        p.Fact(Tr("모델", "Model"), AiModels.Name(model, ChatSides.AccountFor(continued, model)));
        p.Lead = Asked(typed);
        if (continued is null)
        {
            p.Words = Tr("새 대화에서 묻습니다", "Asks in a new chat");
            return;
        }
        var chat = FromChat(continued);
        chat.Subtitle = chat.Accessory;
        string said = continued.Messages.LastOrDefault(m => m.Role == "assistant")?.Text ?? "";
        p.CardsTitle = Tr("이어질 대화", "Continues This Chat");
        p.Cards.Add(new PreviewCard(chat, MarkdownText.Plain(Clip(said, AnswerShown)).Trim()));
    }

    /// Beside its preview an app's row says its name alone, the preview where it is; two results of one name keep their
    /// folders, which tell them apart.
    internal static void LeaveToPreview(List<ResultItem> results)
    {
        foreach (var item in results)
            if (item.Data is AppEntry && results.Count(r => string.Equals(r.Title, item.Title, StringComparison.CurrentCultureIgnoreCase)) == 1)
                item.Subtitle = null;
    }

    private static PreviewLead Asked(string typed) => new() { Text = Clip(typed.Trim(), WordsShown) };

    /// A colour (its codes) or two to compare (the contrast's own facts).
    private static void ColourPreview(ResultPreview p, Brush fill, Detail colour)
    {
        p.Lead = new PreviewLead { Fill = fill };
        foreach (var (label, value) in colour.Meta) p.Fact(label, value);
        if (colour.Show is not { Stops: [var one] }) return;
        p.About = ColorBook.Name(one);
        foreach (var (name, write, _, _) in ValueFormats) p.Fact(name, write(one));
    }

    private static string Cut(string text) => text.Length > WordsShown ? text[..WordsShown] + "…" : text;
}
