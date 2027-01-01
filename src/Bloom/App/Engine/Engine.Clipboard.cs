using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Clip;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.App;

/// Clipboard history: grouped by day, pinned first; Enter pastes into the window that was in front.
internal sealed partial class Engine
{
    private const char PinGlyph = '', UnpinGlyph = '';

    public List<Section> ClipboardView(string text, string kind = "all")
    {
        var sections = new List<Section>();
        var clip = host.Clipboard;
        if (!Settings.Current.ClipHistory)
        {
            var off = new Section(null);
            off.Empty = new(G.Paste, Tr("클립보드 기록 꺼짐", "Clipboard history is off"),
                Tr("기록을 켠 뒤에 복사한 내용부터 저장됩니다.", "What you copy after turning it on is saved."),
                Steps: [new()
                {
                    Title = Tr("기록 켜기", "Turn on history"),
                    StayOpen = true,
                    Run = () =>
                    {
                        SettingEffects.ClipHistory(host, true);
                        host.Window.Refresh(false);
                    },
                }]);
            sections.Add(off);
        }
        var list = clip.Find(text.Trim(), kind);
        var today = DateTime.Today;
        var yesterday = today.AddDays(-1);
        var week = today.AddDays(-7);
        var pinned = new Section(Tr("고정됨", "Pinned"));
        var now = new Section(Tr("오늘", "Today"));
        var last = new Section(Tr("어제", "Yesterday"));
        var recent = new Section(Tr("이번 주", "This week"));
        var older = new Section(Tr("이전", "Older"));
        // Keep the search order in each group, converting each timestamp to local time only once.
        foreach (var e in list)
        {
            var at = e.CopiedAt;
            var group = e.Pinned ? pinned : at >= today ? now : at >= yesterday ? last : at >= week ? recent : older;
            group.Items.Add(FromClip(e, at));
        }
        foreach (var group in new[] { pinned, now, last, recent, older })
            if (group.Items.Count > 0) sections.Add(group);
        if (list.Count == 0 && Settings.Current.ClipHistory)
        {
            var s = new Section(null);
            s.Empty = new(G.Paste, kind != "all" || text.Trim().Length > 0 ? Tr("검색 결과 없음", "No results found") : Tr("클립보드 기록 없음", "No clipboard history"),
                Tr("복사한 텍스트, 이미지, 파일이 저장됩니다. 비밀번호 관리자가 숨긴 항목은 제외됩니다.", "Text, images and files you copy are saved, except what password managers hide."));
            sections.Add(s);
        }
        return sections;
    }

    private ResultItem FromClip(ClipEntry e) => FromClip(e, e.CopiedAt);

    private ResultItem FromClip(ClipEntry e, DateTime copiedAt)
    {
        var clip = host.Clipboard;
        string? url = ClipboardHistory.Url(e);
        var snapshot = new ClipPreview(e.Kind, e.Text, e.Files?.ToArray() ?? Array.Empty<string>(),
            e.Kind == "image" ? ClipboardHistory.ImagePath(e) : "", e.Width, e.Height,
            e.Source, copiedAt, url is not null);
        bool readsFile = snapshot.Kind == "image" || (snapshot.Kind == "files" && snapshot.Files.Length == 1);
        var item = new ResultItem
        {
            Id = e.Id,
            Kind = ItemKind.Clip,
            Title = ClipboardHistory.Title(e),
            Subtitle = ClipboardHistory.Detail(e),
            Accessory = Ago(copiedAt),
            Icon = e.Kind switch
            {
                "image" => IconSpec.Thumb(snapshot.ImagePath),
                "files" when e.Files is { Count: > 0 } f => IconSpec.Shell(f[0]),
                _ when url is not null => IconSpec.Of(G.Link),
                _ when ClipboardHistory.CopiedColor(e.Text ?? "") is { } color => IconSpec.Swatch(ClipSwatch(color)),
                _ => IconSpec.Of(G.Document),
            },
            Data = e,
            PrimaryLabel = Tr("붙여넣기", "Paste"),
            PrimaryGlyph = G.Paste,
            Run = () => _ = clip.Paste(e),
            Detail = readsFile ? null : () => ClipDetail(snapshot),
            ReadDetail = readsFile ? () => ClipDetail(snapshot) : null,
            Steps = () => ClipSteps(e, url),
            PreviewKey = e.Id + (e.Pinned ? ":pinned" : ""),
        };
        item.MoreActions = () =>
        {
            var list = new List<ActionItem> { ClipCopy(e) };
            if (ClipOpen(e, url) is { } open) list.Add(open);
            if (ClipOpenWith(e) is { } other) list.Add(other);
            if (e.Kind == "text")
                list.Add(new ActionItem
                {
                    Title = Tr("AI에게 이 텍스트로 묻기", "Ask AI with this text"),
                    Glyph = G.Sparkle,
                    StayOpen = true,
                    Run = () => host.Window.ShowChat(host.Chats.New(), null, (Tr("복사한 텍스트", "Copied text"), "", e.Text ?? "")),
                });
            if (ClipSave(e) is { } save) list.Add(save);
            list.Add(ClipPin(e));
            if (ClipSkip(e) is { } skip) list.Add(skip);
            list.Add(new ActionItem
            {
                Title = Tr("이 항목 삭제", "Delete this item"),
                Keys = "Ctrl+Delete",
                Glyph = G.Delete,
                Group = ActionGroup.Away,
                StayOpen = true,
                Run = () =>
                {
                    var back = clip.Delete(e);
                    host.Window.Refresh(false);
                    host.Window.ShowUndo(Tr("삭제 완료", "Deleted"), back); // not what it was: it may have been deleted for that
                },
            });
            list.Add(new ActionItem
            {
                Title = Tr("기록 모두 지우기 (고정 빼고)", "Clear all history (except pinned)"),
                Glyph = G.Delete,
                Danger = true,
                StayOpen = true,
                Run = () => host.Window.Confirm(ClearQuestion(clip.Find("").Count(x => !x.Pinned)),
                    Tr("고정한 항목은 그대로 남습니다.", "Pinned items stay."), new ActionItem
                    {
                        Title = Tr("모두 지우기", "Clear all"),
                        Glyph = G.Delete,
                        Danger = true,
                        StayOpen = true,
                        Run = () =>
                        {
                            int n = clip.Clear();
                            host.Window.Refresh(false);
                            host.Window.ShowToast(Tr($"{n}개 삭제 완료", $"Deleted {n} items"));
                        },
                    }),
            });
            return list;
        };
        return item;
    }

    private static string ClearQuestion(int many) => Tr($"클립보드 기록 {many}개를 지웁니다", $"Clear {many} clipboard items?");
}
