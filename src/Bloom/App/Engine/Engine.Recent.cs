using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.App;

/// 최근 파일: what Windows lists as recently opened, with the preview pane; also the root's file results
/// while Everything is off, and a home block.
internal sealed partial class Engine
{
    public List<Section> RecentView(string text)
    {
        var q = new Query(text);
        var all = RecentFiles.List();
        var list = q.IsEmpty ? all : Score(all, f => f.Match, q).ToList();
        var s = new Section(q.IsEmpty ? Tr("최근에 연 항목", "Recently Opened") : Tr("결과", "Results"), Tr($"{list.Count}개", $"{list.Count}"));
        foreach (var f in list.Take(100)) s.Items.Add(FromRecent(f));
        if (s.Items.Count == 0)
            s.Empty = all.Count == 0
                ? new(G.Clock, Tr("최근 항목 없음", "No recent items"),
                    Tr("최근 파일을 보려면 Windows 시작 설정에서 최근 항목 표시를 켜세요.", "To see recent files, turn on “Show recently opened items” in Windows Start settings."),
                    Steps: [new() { Title = Tr("Windows 설정 열기", "Open Windows settings"), Run = () => Launch.Open("ms-settings:personalization-start") }])
                : new(G.Search, Tr($"‘{text.Trim()}’ 항목이 없습니다", $"No recent items match ‘{text.Trim()}’"),
                    Tr($"최근에 연 항목 {all.Count}개에서 찾았습니다.", $"Searched {all.Count} recent items."),
                    Steps: [new() { Title = Tr("모든 파일에서 찾기", "Search all files"), StayOpen = true, Run = () => { host.Window.SetFileKind("all"); host.OpenView(Mode.Files, text); } }]);
        return new List<Section> { s };
    }

    /// The root without Everything (none runs, or the embedded one still builds its first index): recent files whose
    /// name matches (at most 4) — files in the root switched off (설정 > 검색 > 파일도 함께 찾기) keeps these out too.
    private Section? RootRecent(Query q)
    {
        if (!Settings.Current.FilesInRoot || host.EverythingReady) return null;
        if (q.Lower.Length < 2) return null;
        var found = Score(RecentFiles.List(), f => f.Match, q).Take(4).ToList();
        if (found.Count == 0) return null;
        var s = new Section(Tr("최근 파일", "Recent Files")) { OrderKey = ResultOrder.Files }; // in the files' place
        foreach (var f in found) s.Items.Add(FromRecent(f));
        return s;
    }

    private ResultItem FromRecent(RecentFile f)
    {
        var item = FromPath(f.Path, f.Folder);
        item.Accessory = Ago(f.Opened);
        return item;
    }
}
