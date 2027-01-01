using System;
using System.IO;
using System.Linq;
using System.Windows;
using Bloom.Addons;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The usage settings the home cards and the taskbar share (one setting each, wherever its row is): 아이콘 색 (on
/// 설정 > 테마 and the taskbar page), 이름표 and each account's bar (the taskbar page), and each account's logo
/// (설정 > AI 계정). They reach the taskbar through the usage file (UsageExport) and the add-on's values (아이콘 색). The
/// home's shape and layout are its own.
internal sealed partial class SettingsView
{
    /// 아이콘 색: Settings.UsageLogo, written to the add-on's usage.logoColor too; each choice drawn (AddonPictures).
    private void UsageLogoRow(AddonValues? values, LineWords sub, string filter) =>
        Pictures(Tr("아이콘 색", "Icon color"), sub, new[] { ("brand", Tr("원래 색", "Original color")), ("mono", Tr("단색", "Single color")) }
            .Select(o => (o.Item1, o.Item2, AddonPictures.Logo(o.Item1))).ToArray(),
            Settings.Current.UsageLogo == "mono" ? "mono" : "brand", v =>
            {
                SetUsageLogo(v, values ?? AddonHub.Taskbar.Values);
                host.Window.Refresh(true);
            }, filter);

    /// 홈 사용량 모양: how the home draws the accounts (UsageShapes), each choice drawn (AddonPictures), and set in under it
    /// for the gauge whether each limit has one.
    private void UsageShapeRows(string filter)
    {
        Pictures(Tr("홈 사용량 모양", "Usage style on Home"), Unsaid(Tr("스타일을 바꿔도 이 모양은 그대로입니다. 작업표시줄 사용량 모양은 따로 정합니다", "Stays the same when you change the style. The taskbar has its own usage style")),
            [.. UsageShapes.All.Select(s => (UsageShapes.Key(s), UsageShapes.Name(s), AddonPictures.Shape(s)))], UsageShapes.Key(UsageShapes.Now), v =>
            {
                Settings.Current.UsageShape = v;
                host.Window.Refresh(true);
                RebuildSoon(); // the gauge alone has the choice under it
            }, filter);
        if (collected is null && UsageShapes.Now != UsageShape.Gauge) return;
        indenting = true;
        SwitchRow(Tr("한도별 게이지 표시", "Show a gauge for each limit"),
            Unsaid(Tr("5시간, 주간, 모델별 한도마다 게이지를 따로 표시합니다. 끄면 대표 한도에만 표시합니다", "Every 5-hour, weekly, and per-model limit has a gauge of its own. When off, only the main limit has one")),
            Settings.Current.UsageEveryLimit, v =>
            {
                Settings.Current.UsageEveryLimit = v;
                host.Window.Refresh(true);
            }, filter);
        indenting = false;
    }

    /// 홈 사용량 배치: how several accounts stand on the home (UsageLayouts), each choice drawn (AddonPictures).
    private void UsageLayoutRow(string filter) =>
        Pictures(Tr("홈 사용량 배치", "Usage layout on Home"), Hover(Tr("계정이 둘 이상일 때 적용됩니다. 자동은 블록 크기에 맞춥니다", "Applies to two or more accounts. Auto follows the block size")),
            [.. UsageLayouts.All.Select(l => (UsageLayouts.Key(l), UsageLayouts.Name(l), AddonPictures.Layout(l)))], UsageLayouts.Key(UsageLayouts.Now), v =>
            {
                Settings.Current.UsageLayout = v;
                host.Window.Refresh(true);
            }, filter);

    internal static void SetUsageLogo(string v, AddonValues? values)
    {
        Settings.Current.UsageLogo = v == "mono" ? "mono" : "brand";
        values?.Set("usage.logoColor", Settings.Current.UsageLogo);
    }

    /// 이름표: the usage file's tag; each choice drawn (AddonPictures).
    private void UsageTagRow(string filter) =>
        Pictures(Tr("이름표", "Label"), Unsaid(Tr("아이콘 옆에 적습니다. 이름이 없는 계정은 요금제를 적습니다", "Shown next to the icon. Accounts without a custom name show their plan")),
            new[] { ("none", Tr("없음", "None")), ("name", Tr("이름", "Name")), ("plan", Tr("요금제", "Plan")) }
                .Select(o => (o.Item1, o.Item2, AddonPictures.Tag(o.Item1))).ToArray(),
            Settings.Current.UsageTag is "name" or "plan" ? Settings.Current.UsageTag : "none", v =>
            {
                Settings.Current.UsageTag = v;
                UsageExport.Changed();
            }, filter);

    /// One line per account with usage: which of its limits the taskbar shows (the week until one is picked). The
    /// accounts are the user's data: collecting skips them.
    private void UsageBarRows(string filter)
    {
        if (collected is not null) return;
        foreach (var card in AiUsage.Accounts.Where(c => c.Balance is null))
        {
            if (AiAccounts.Find(card.Id) is not { } a) continue;
            var bars = UsageExport.Bars(card);
            if (bars.Count == 0) continue;
            string title = a.Alias is { Length: > 0 } alias && !Demo.On ? alias : card.Name;
            if (bars.Count == 1)
            {
                Add(title, Tr($"이 요금제는 {bars[0].name} 한도만 있습니다", $"This plan only has a {bars[0].name} limit"), null, null, null, filter);
                continue;
            }
            string now = bars.Exists(b => b.key == a.Bar) ? a.Bar! : bars.Exists(b => b.key == "week") ? "week" : bars[0].key;
            Choice(title, card.Plan, bars.ToArray(), now, v =>
            {
                a.Bar = v;
                UsageExport.Changed();
            }, filter);
        }
    }

    /// An account's own logo gone, its company's (OfficialLogos) back.
    private void ClearUsageIcon(AiAccount a)
    {
        UsageIcons.Clear(a);
        host.Window.Refresh(true);
        RebuildInPlace();
    }

    /// Asks for a file to be the account's logo on the home's card and the taskbar.
    private void PickUsageIcon(AiAccount a)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Title = AiAccounts.Label(a), Filter = Tr("로고 (*.svg;*.png;*.ico)|*.svg;*.png;*.ico", "Logo (*.svg;*.png;*.ico)|*.svg;*.png;*.ico") };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
        try
        {
            UsageIcons.Pick(a, dlg.FileName);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("usage icon", e);
            ConfirmWindow.Tell(Window.GetWindow(this), AiAccounts.Label(a), Tr("그 파일을 아이콘으로 가져오지 못했습니다.", "Could not import that file as an icon."));
            return;
        }
        host.Window.Refresh(true);
        RebuildInPlace();
    }
}
