using System.Windows;
using System.Windows.Controls;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// 내장 Everything on 설정 › 런처 (its one line under 검색 결과) and 설정 › 정보 (its license).
internal sealed partial class SettingsView
{
    private const string VoidtoolsSite = "https://www.voidtools.com/";

    /// Everything: the embedded one's switch, the line under it saying which Everything finds the files and how many it
    /// holds (counted again as the page is built; the line follows), and '모든 드라이브 빠르게 찾기' while it is offered.
    private void EverythingRow(Settings s, string filter)
    {
        const string title = "Everything";
        if (collected is not null) // collecting asks no program
        {
            Add(title, Tr("내장 Everything 켜고 끄기, 모든 드라이브 빠르게 찾기", "Turn built-in Everything on or off, Fast Search on All Drives"), null, null, null, filter);
            WorkRow(s, filter);
            return;
        }
        var sw = Toggle(s.EmbeddedEverything, Kept(title, s.EmbeddedEverything, v => s.EmbeddedEverything = v, alone: true), out var toggle); // Settings.Saved starts or stops it
        FrameworkElement control = sw;
        if (host.AllDrivesOffered)
        {
            var end = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var fast = RowButton(Host.AllDrivesLabel, () => _ = host.SearchAllDrives(Window.GetWindow(this)));
            fast.Margin = new Thickness(0, 0, 10, 0);
            end.Children.Add(fast);
            end.Children.Add(sw);
            control = end;
        }
        if (Add(title, host.EverythingLine(), control, toggle, null, filter) is not null) host.RefreshEverythingCount();
        WorkRow(s, filter);
    }

    /// What the embedded one leaves out, taken in on request (Settings.EverythingWork).
    private void WorkRow(Settings s, string filter) =>
        SwitchRow(Tr("임시 파일과 개발용 폴더도 찾기", "Include Temporary and Developer Folders"),
            Hover(Tr("휴지통, 임시 폴더, node_modules, .git, Unity 캐시까지 검색 대상에 포함합니다. 메모리를 더 씁니다", "Also indexes the Recycle Bin, temporary folders, node_modules, .git and Unity caches. Uses more memory"), Tr("메모리를 더 씁니다", "Uses more memory")),
            s.EverythingWork, v => s.EverythingWork = v, filter);

    /// 설정 › 정보 › 라이선스's second line: the embedded Everything is voidtools' program under its own license.
    private void EverythingLicenseRow(string filter) =>
        Add("Everything by voidtools", Hover(Tr("내장 Everything은 voidtools의 별도 프로그램입니다. MIT 라이선스와 BSD-3-Clause(PCRE)를 따릅니다.", "Built-in Everything is a separate program by voidtools, under the MIT License and BSD-3-Clause (PCRE)."), "MIT, BSD-3-Clause (PCRE)"),
            EverythingLicenseButtons(), Host.OpenEverythingLicense, null, filter);

    private static FrameworkElement EverythingLicenseButtons()
    {
        var end = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var license = RowButton(Tr("라이선스 보기", "View License"), Host.OpenEverythingLicense);
        license.Margin = new Thickness(0, 0, 10, 0);
        end.Children.Add(license);
        end.Children.Add(RowButton("voidtools.com", () => Launch.Open(VoidtoolsSite)));
        return end;
    }

    /// The embedded Everything started, stopped, finished its index or was counted: 런처 follows where it is scrolled to.
    private void OnEverything() => Follow(() => current == "launcher" || lastFilter.Length > 0, true);
}
