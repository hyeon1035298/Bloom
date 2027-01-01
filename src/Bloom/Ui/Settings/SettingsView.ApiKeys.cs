using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// 설정 > AI 계정's API keys: a line per provider with a key (ApiProviders), a click opens its menu (test and refresh
/// the models, change the key, remove it); the ones without a key in one list (API 키 추가…) that asks for the key.
/// The key itself is never shown; the line says only that one is stored.
internal sealed partial class SettingsView
{
    private void ApiKeyRows(string filter)
    {
        Header(Tr("API 키", "API Keys"), Tr("이 PC에만 암호화해 저장합니다", "Encrypted and stored only on this PC"),
            tip: Tr("이 PC에만 암호화해 저장하며 각 제공자에 보내는 요청에만 씁니다", "Encrypted and stored only on this PC, used only for requests to their provider"));
        var missing = new List<ApiProvider>();
        foreach (var p in ApiProviders.All)
        {
            if (collected is not null || !ApiKeys.Has(p.Id)) // collecting reads no keys
            {
                missing.Add(p);
                continue;
            }
            int count = ApiCatalog.Models(p.Id).Count;
            string status = ApiCatalog.Refreshing(p.Id) ? Tr("모델 목록 불러오는 중…", "Loading model list…")
                : ApiCatalog.Failure(p.Id) is { } failure ? failure.Split('\n')[0]
                : Tr($"키 저장됨, 모델 {count}개", $"Key saved, {count} models");
            MenuRow(p.Name, status, null, [], end => OpenMenu(ApiKeyChoices(p), end), filter);
        }
        if (missing.Count == 0) return;
        // the providers with no key in one list: picking one asks for its key (ApiKeyWindow); their names find the line
        var sub = Hover(Tr($"키가 없는 제공자: {string.Join(", ", missing.Select(p => p.Name))}", $"Providers without a key: {string.Join(", ", missing.Select(p => p.Name))}"));
        if (Record(Tr("API 키 추가…", "Add API Key…"), sub, filter)) return;
        var dd = new Dropdown(missing.Select(p => (p.Id, p.Name, (string?)null)).ToArray(), Tr("제공자 고르기", "Choose Provider"), onLine: true);
        dd.Picked += id =>
        {
            if (missing.Find(p => p.Id == id) is { } p) EnterApiKey(p);
            RebuildSoon(); // the list shows its prompt again (or the new key's line)
        };
        dropdowns.Add(dd);
        Add(Tr("API 키 추가…", "Add API Key…"), sub, dd, dd.Open, null, filter);
    }

    /// A stored key's menu: test it (the model list asked again), another key, or no key.
    internal List<ActionItem> ApiKeyChoices(ApiProvider p) =>
    [
        new() { Title = Tr("연결 테스트와 모델 새로 고침", "Test connection and refresh models"), Run = () => _ = RefreshApiModels(p) },
        new() { Title = Tr("키 바꾸기", "Change Key"), Run = () => EnterApiKey(p) },
        new(),
        new() { Title = Tr("키 삭제", "Delete Key"), Danger = true, Run = () => _ = RemoveApiKey(p) },
    ];

    private async Task RemoveApiKey(ApiProvider p)
    {
        if (ConfirmWindow.Ask(Window.GetWindow(this), Tr("키 삭제", "Delete Key"), Tr($"이 PC에서 {p.Name} API 키와 모델 목록을 삭제합니다.", $"Delete the {p.Name} API key and model list from this PC."),
            MessageBoxResult.No, (Tr("삭제", "Delete"), MessageBoxResult.Yes, ButtonTone.Danger), (Tr("취소", "Cancel"), MessageBoxResult.No, ButtonTone.Plain)) != MessageBoxResult.Yes) return;
        ApiCatalog.Forget(p.Id); // at once: a refresh under way publishes nothing
        await ApiKeys.RemoveAsync(p.Id); // DPAPI and the file off the UI thread
        ApiBalances.Forget(p.Id); // its card on the home goes with it
        if (p.Balance != ApiBalanceWay.None) _ = AiUsage.RefreshBalances();
        Build(lastFilter);
    }

    private void EnterApiKey(ApiProvider p)
    {
        if (ApiKeyWindow.Ask(Window.GetWindow(this), p) is not { } key) return;
        _ = StoreApiKey(p, key);
    }

    private async Task StoreApiKey(ApiProvider p, string key)
    {
        await ApiKeys.SetAsync(p.Id, key); // stored before the look, which reads it
        ApiCatalog.ClearUnusable(p.Id); // models the old key was refused may open to this one
        Build(lastFilter);
        if (p.Balance != ApiBalanceWay.None)
        {
            ApiBalances.Forget(p.Id); // another key's balance is not this one's
            _ = AiUsage.RefreshBalances(); // its card on the home, from the new key (no CLI is asked for it)
        }
        await RefreshApiModels(p);
    }

    /// Asks the provider for its models with the stored key (the key's test) and tells how it went; a look that a newer
    /// one (another key, a removal) overtook says nothing.
    private async Task RefreshApiModels(ApiProvider p)
    {
        var (current, error) = await ApiCatalog.RefreshAsync(p);
        if (!current) return;
        Build(lastFilter);
        int count = ApiCatalog.Models(p.Id).Count;
        ConfirmWindow.Tell(Window.GetWindow(this), p.Name, error ?? Tr($"연결되었습니다. 모델 {count}개를 불러왔습니다.", $"Connected. Loaded {count} models."));
    }
}
