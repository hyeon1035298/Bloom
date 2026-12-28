using System;
using System.Collections.Generic;
using Bloom.Browser;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.App;

/// Quicklinks ("yt 고양이") and the form that makes and edits them.
internal sealed partial class Engine
{
    public ResultItem FromQuicklink(Quicklink l, string? query)
    {
        string? h = Quicklinks.HostOf(l.Plain);
        string id = "ql:" + l.Id;
        bool needsWords = l.TakesQuery && string.IsNullOrWhiteSpace(query);
        var item = new ResultItem
        {
            Id = id,
            Kind = ItemKind.Quicklink,
            Title = query is { Length: > 0 } && !needsWords ? $"{l.Name} “{query.Trim()}”" : l.Name,
            Subtitle = h,
            Accessory = Tr("바로 가기", "Shortcut"),
            Icon = Favicons.Cached(l.Plain) is { } site ? IconSpec.Thumb(site) : IconSpec.Of(G.Link),
            Data = l,
            PrimaryLabel = needsWords ? Tr("검색어 입력", "Enter query") : Tr("열기", "Open"),
            StayOpen = needsWords,
            AsFavorite = l.TakesQuery ? null : new Favorites.Entry { Id = id, Kind = "quicklink", Title = l.Name, Subtitle = h, Target = l.Id },
        };
        string Url() => l.TakesQuery ? l.For(query ?? "") : l.Url;
        item.Run = needsWords
            ? () => host.OpenView(Mode.Root, (l.Keyword is { Length: > 0 } kw ? kw : l.Name) + " ")
            : () =>
            {
                Usage.Touch(id);
                Web.Open(Url());
            };
        item.MoreActions = () =>
        {
            var list = needsWords ? new List<ActionItem>() : LinkActions(Url(), id);
            list.Add(new ActionItem { Title = Tr("바로 가기 편집", "Edit shortcut"), Glyph = G.Pen, Group = ActionGroup.Item, StayOpen = true, Run = () => host.Window.StartForm(QuicklinkForm(l, null, null)) });
            list.Add(new ActionItem
            {
                Title = Tr("바로 가기 삭제", "Delete shortcut"),
                Glyph = G.Delete,
                Danger = true,
                StayOpen = true,
                Run = () => host.Window.Confirm(Tr($"‘{l.Name}’ 바로 가기를 삭제합니다", $"Delete shortcut ‘{l.Name}’?"), null, new ActionItem
                {
                    Title = Tr("삭제", "Delete"),
                    Glyph = G.Delete,
                    Danger = true,
                    StayOpen = true,
                    Run = () =>
                    {
                        Quicklinks.Remove(l);
                        Favorites.Remove(id);
                        host.Window.Refresh(false);
                    },
                }),
            });
            return list;
        };
        return item;
    }

    /// "yt 고양이" in the root list: the quicklink with the words, above everything else.
    internal Section? TypedQuicklink(string text)
    {
        if (Quicklinks.Typed(text) is not { } t) return null;
        var s = new Section(Tr("사이트 바로 가기", "Site Shortcuts"));
        s.Items.Add(FromQuicklink(t.link, t.query));
        return s;
    }

    public List<Section> QuicklinksView(string text)
    {
        var q = new Query(text);
        string title = Tr("새 바로 가기", "New Shortcut");
        string? typed = Quicklinks.Normalize(text);
        void Create() => host.Window.StartForm(QuicklinkForm(null, typed, null));

        var mine = new Section(Tr("사이트 바로 가기", "Site Shortcuts"));
        foreach (var l in Quicklinks.Current.Items)
        {
            if (!q.IsEmpty && Matcher.Score(q, l.Match) <= 0) continue;
            var item = FromQuicklink(l, null);
            item.Accessory = null;
            item.Keyword = l.Keyword;
            item.Detail = () => new Detail { Text = l.Url }.Add(Tr("단축어", "Keyword"), l.Keyword);
            item.Steps = () => item.MoreActions!().FindAll(a => a.Keys == "Ctrl+Shift+C" || a.Part == ActionGroup.Item);
            mine.Items.Add(item);
        }
        if (mine.Items.Count > 0)
        {
            mine.Note = Tr($"{mine.Items.Count}개", $"{mine.Items.Count}");
            if (typed is null) mine.Choice = () => NewButton(title, _ => Create());
        }
        else if (typed is null)
            mine.Empty = new(G.Link, q.IsEmpty ? Tr("아직 만든 바로 가기가 없습니다", "No shortcuts yet") : Tr($"‘{text.Trim()}’ 바로 가기가 없습니다", $"No shortcuts match ‘{text.Trim()}’"),
                Steps: [new() { Title = title, StayOpen = true, Run = Create }]);
        if (typed is null) return [mine];

        var top = new Section(null);
        top.Items.Add(new ResultItem
        {
            Id = "ql:new",
            Kind = ItemKind.Command,
            Title = title,
            Subtitle = typed,
            Icon = IconSpec.Of(G.Add),
            PrimaryLabel = Tr("만들기", "Create"),
            StayOpen = true,
            Run = Create,
            PreviewKey = "ql:new:" + typed,
            Detail = () => new Detail { About = Quicklinks.HostOf(typed), Text = typed },
        });
        return mine.Items.Count > 0 ? [top, mine] : [top];
    }

    /// New (or changed) quicklink: address, name and keyword.
    public FormSpec QuicklinkForm(Quicklink? edit, string? url, string? name)
    {
        var f = new FormSpec { Title = edit is null ? Tr("새 바로 가기", "New Shortcut") : Tr("바로 가기 편집", "Edit shortcut"), Back = Mode.Quicklinks };
        f.PreviewTitle = Tr("열릴 주소", "URL to open");
        f.Preview = text => Quicklinks.Normalize(text) is { } address ? new Quicklink { Url = address }.For("Bloom") : "";
        f.Fields.Add(new FormField
        {
            Label = Tr("주소", "URL"),
            Hint = Tr("검색어 자리는 {query}", "Use {query} for search terms"),
            Value = edit?.Url ?? url ?? "",
            Check = v => Quicklinks.Normalize(v) is { } u ? (u, null) : (null, Tr("주소를 확인하세요 (예 naver.com 또는 https://…)", "Check the URL (e.g. naver.com or https://…)")),
        });
        f.Fields.Add(new FormField
        {
            Label = Tr("이름", "Name"),
            Hint = Tr("검색에 사용할 이름", "Name used for searching"),
            Value = edit?.Name ?? name ?? "",
            Check = v => v.Trim().Length > 0 ? (v.Trim(), null) : (null, Tr("이름을 입력하세요", "Enter a name")),
        });
        bool KeywordRequired() => f[0].Contains("{query}", StringComparison.OrdinalIgnoreCase);
        f.Fields.Add(new FormField
        {
            Label = Tr("단축어", "Keyword"),
            Hint = Tr("예) yt", "e.g. yt"),
            Value = edit?.Keyword ?? "",
            KeywordRequired = KeywordRequired,
            Check = v =>
            {
                string k = v.Trim().ToLowerInvariant();
                if (k.Length == 0) return KeywordRequired() ? (null, Tr("검색어가 포함된 주소에는 단축어를 입력하세요", "Enter a keyword for URLs containing a search query")) : ("", null);
                if (k.Contains(' ')) return (null, Tr("공백 없는 단축어를 입력하세요", "Enter a keyword without spaces"));
                if (!UserCommands.KeywordFree(k, edit?.Id))
                    return (null, Tr($"‘{k}’ 단축어가 이미 사용 중입니다. 다른 단축어를 입력하세요", $"Keyword '{k}' is already in use. Enter a different keyword"));
                return (k, null);
            },
        });
        f.Prepare = (form, step) =>
        {
            var field = form.Fields[step];
            if (field.Value.Length > 0) return;
            if (step == 1) field.Value = Quicklinks.SuggestName(form[0]);
            else if (step == 2) field.Value = Quicklinks.SuggestKeyword(form[1], edit?.Id);
        };
        f.Done = form =>
        {
            var l = edit is null ? Quicklinks.New(form[1], form[0], form[2].Length > 0 ? form[2] : null) : new Quicklink { Id = edit.Id, Name = form[1], Url = form[0], Keyword = form[2].Length > 0 ? form[2] : null };
            Quicklinks.Upsert(l);
            host.Window.Go(Mode.Quicklinks);
            host.Window.ShowToast(edit is null ? Tr("바로 가기 추가 완료", "Shortcut added") : Tr("바로 가기 저장 완료", "Shortcut saved"));
        };
        return f;
    }

}
