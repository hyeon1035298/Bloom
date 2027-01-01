using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// 설정 › AI 채팅 › 다른 AI와 고급 › omp 모델 목록: the list the chat's model menu uses (add from `omp models` by provider or by hand,
/// rename, a starting thinking level per model, order, remove) and the button that reads `omp models` again.
internal sealed partial class SettingsView
{
    private bool addOpen; // the add screen is open
    private string addQuery = ""; // what is searched in it
    private string? addProvider; // the provider whose models are listed (when nothing is searched)
    private string? renaming; // the listed model whose name is typed under its row
    private bool refreshing;
    private string refreshNote = "";

    /// The models a picker offers: omp's own default, the models of the menus (OmpModelList.Slugs), and `keep` when it is
    /// not among them (a model typed in by hand).
    private static (string value, string label, string? sub)[] ListOptions(string keep)
    {
        var slugs = OmpModelList.Slugs();
        var list = new List<(string value, string label, string? sub)> { ("", OmpCli.ShortName(""), Tr("omp에 설정된 기본 모델로 답합니다", "Replies using the default model configured in omp")) };
        list.AddRange(slugs.Select(slug => (slug, OmpModelList.NameOf(slug), (string?)slug)));
        if (keep.Length > 0 && !slugs.Contains(keep)) list.Insert(1, (keep, OmpModelList.NameOf(keep), keep));
        return list.ToArray();
    }

    private void PageOmpModels(Settings s, string filter)
    {
        Header(Tr("omp 모델 목록", "omp Model List"));
        var items = OmpModelList.Items.ToList();
        foreach (var m in items)
        {
            string slug = m.Slug, name = OmpModelList.NameOf(slug);
            var at = Here(name);
            bool gone = OmpModelList.Gone(slug);
            string sub = slug + (gone ? Tr(", omp 목록에 없음 (그대로 둠)", ", not in omp list (kept as-is)") : "");
            var ctl = new StackPanel { Orientation = Orientation.Horizontal };
            var levels = OmpCatalog.LevelsOf(slug);
            if (levels.Length > 1)
            {
                var opts = new[] { ("", Tr("기본 단계", "Default Level"), (string?)null) }.Concat(levels.Select(l => (l, AiModels.EffortName(l), (string?)null))).ToArray();
                var dd = new Dropdown(opts, m.Effort is { Length: > 0 } e && levels.Contains(e) ? e : "", onLine: true) { Margin = new Thickness(8, 0, 0, 0), ToolTip = Tr("이 모델로 새 대화를 시작할 때의 생각 수준", "Thinking level when starting a new chat with this model") };
                dd.Picked += v => History.Change(at, () => OmpModelList.SetEffort(slug, v));
                dropdowns.Add(dd);
                ctl.Children.Add(dd);
            }
            ctl.Children.Add(ToolUi.Button(G.Up, Tr("위로", "Move Up"), () => Moved(at, slug, -1)));
            ctl.Children.Add(ToolUi.Button(G.Down, Tr("아래로", "Move Down"), () => Moved(at, slug, 1)));
            ctl.Children.Add(ToolUi.Button(G.Close, Tr("목록에서 빼기", "Remove from List"), () =>
            {
                History.Change(at, () => OmpModelList.Remove(slug));
                RebuildSoon();
            }));
            Add(name, sub, ctl, () =>
            {
                renaming = renaming == slug ? null : slug; // Enter / a click: the name can be typed
                RebuildSoon();
            }, null, filter);
            if (renaming == slug)
                Field(Tr("표시 이름", "Display Name"), Hover(Tr($"메뉴에 보이는 이름, 비우면 기본 이름 ({OmpCli.ShortName(slug)})", $"Name shown in the menu, leave blank for default ({OmpCli.ShortName(slug)})")), m.Name, OmpCli.ShortName(slug), v =>
                {
                    OmpModelList.Rename(slug, v);
                    renaming = null;
                }, filter);
        }
        if (items.Count == 0)
            Add(Tr("목록이 비어 있습니다", "List is empty"), Hover(Tr("모델을 추가하기 전까지 채팅창 모델 메뉴에는 omp 기본 모델만 표시됩니다", "Until you add models, only the omp default model appears in the chat model menu"), Tr("지금은 omp 기본 모델만 씁니다", "Only the omp default model for now")), null, null, null, filter);

        Add(addOpen ? Tr("추가 화면 닫기", "Close Add Panel") : Tr("모델 추가", "Add Model"),
            Unsaid(Tr("omp가 아는 모델을 제공자별로 찾아 고릅니다", "Browse and pick models known to omp by provider")), null, () =>
            {
                addOpen = !addOpen;
                addQuery = "";
                addProvider = null;
                RebuildSoon();
            }, null, filter);
        Field(Tr("직접 추가", "Add Manually"), Unsaid(Tr("제공자/모델 모양으로 적고 Enter, 예) anthropic/claude-sonnet-5-5", "Enter as provider/model and press Enter (e.g. anthropic/claude-sonnet-5-5)")), null, "provider/model",
            v =>
            {
                if (v.Length > 0) OmpModelList.Add(v);
            }, filter, v => v.Contains('/') ? OmpModelList.Contains(v.Trim()) ? Tr("이미 목록에 있습니다", "Already in the list") : null : Tr("제공자/모델 모양이어야 합니다", "Must be in provider/model format"));
        string when = OmpCatalog.Read is { } t ? t.ToString("yyyy-MM-dd HH:mm") : Tr("아직 읽지 않음", "Not loaded yet");
        Add(refreshing ? Tr("불러오는 중…", "Loading…") : Tr("omp 모델 목록 새로고침", "Refresh omp Model List"),
            Hover(Tr($"omp models를 지금 다시 읽습니다 ({OmpCatalog.All.Count}개, 마지막 {when})", $"Reloads omp models now ({OmpCatalog.All.Count} models, last updated {when})"), Tr($"{OmpCatalog.All.Count}개, {when}", $"{OmpCatalog.All.Count} models, {when}") + refreshNote), null, () =>
            {
                if (refreshing) return;
                refreshing = true;
                refreshNote = "";
                RebuildSoon();
                _ = OmpCatalog.Refresh(ok => Dispatcher.BeginInvoke(() =>
                {
                    refreshing = false;
                    refreshNote = ok ? "" : Tr(", 읽지 못했습니다. omp를 확인하세요", ", failed to load. Check omp");
                    Build(lastFilter);
                }));
            }, null, filter);
        if (addOpen) AddScreen(filter);
    }

    private void Moved(SettingsHistory.Place at, string slug, int d)
    {
        History.Change(at, () => OmpModelList.Move(slug, d));
        RebuildSoon();
    }

    /// Search and pick from the catalog; nothing searched = the providers in a list (one opens to its models), else the
    /// matches grouped under their provider.
    private void AddScreen(string filter)
    {
        var all = OmpCatalog.All;
        Header(Tr("추가할 모델", "Models to Add"));
        Field(Tr("찾기", "Search"), Hover(Tr("글자로 찾습니다 (제공자 이름도 가능). 비우면 제공자별로 표시합니다", "Filter by text (including provider name). Leave blank to group by provider")), addQuery, Tr("예: gemini", "e.g. gemini"), v =>
        {
            addQuery = v;
            addProvider = null;
        }, filter);
        if (all.Count == 0)
        {
            Add(Tr("모델 목록이 아직 없습니다", "No model list yet"), Tr("위의 ‘omp 모델 목록 새로고침’을 누르세요", "Click 'Refresh omp Model List' above"), null, null, null, filter);
            return;
        }
        var words = addQuery.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 0)
        {
            Header(Tr("제공자", "Providers"));
            foreach (var g in all.GroupBy(e => e.Provider).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
            {
                string provider = g.Key;
                bool open = addProvider == provider;
                Add(provider, Tr($"{g.Count()}개 모델", $"{g.Count()} models"), null, () =>
                {
                    addProvider = open ? null : provider;
                    RebuildSoon();
                }, null, filter);
                if (open) ModelRows(g, 80, filter);
            }
            return;
        }
        int shown = 0;
        foreach (var g in all.Where(e => words.All(w => e.Slug.Contains(w, StringComparison.OrdinalIgnoreCase))).GroupBy(e => e.Provider).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
        {
            Header(g.Key + ", " + g.Count());
            ModelRows(g, 30, filter);
            shown += g.Count();
        }
        if (shown == 0) Add(Tr("찾은 모델이 없습니다", "No matching models found"), Tr("‘직접 추가’에 제공자/모델을 적어도 됩니다", "You can also enter provider/model in 'Add Manually'"), null, null, null, filter);
    }

    private void ModelRows(IEnumerable<OmpCatalog.Entry> models, int cap, string filter)
    {
        var list = models.ToList();
        foreach (var e in list.Take(cap))
        {
            string slug = e.Slug;
            bool have = OmpModelList.Contains(slug);
            var at = Here(OmpCli.ShortName(slug));
            string levels = e.Thinking.Length == 0 ? Tr("생각 단계 없음", "No thinking levels") : string.Join(", ", e.Thinking.Select(AiModels.EffortName));
            Add(at.Line, slug + ", " + levels + (have ? Tr(", 목록에 있음", ", in list") : ""), null, () =>
            {
                History.Change(at, () =>
                {
                    if (have) OmpModelList.Remove(slug);
                    else OmpModelList.Add(slug);
                });
                RebuildSoon();
            }, null, filter);
        }
        if (list.Count > cap)
            Add(Tr($"…외 {list.Count - cap}개", $"…and {list.Count - cap} more"), Tr("위 찾기에 글자를 넣어 좁히세요", "Type in Search above to narrow results"), null, null, null, filter);
    }
}
