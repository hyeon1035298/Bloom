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
    /// holds (counted again as the page is built; the line follows), and 'C: 빠르게 찾기' while it is offered.
    private void EverythingRow(Settings s, string filter)
    {
        const string title = "Everything";
        if (collected is not null) // collecting asks no program
        {
            Add(title, Tr("내장 Everything 켜고 끄기, C: 빠르게 찾기", "Turn built-in Everything on or off, Fast C: Search"), null, null, null, filter); // copy-ok until 2027-12-31: the button's name
            return;
        }
        var sw = Toggle(s.EmbeddedEverything, v => s.EmbeddedEverything = v, out var toggle); // Settings.Saved starts or stops it
        FrameworkElement control = sw;
        if (host.FastCOffered)
        {
            var end = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var fast = RowButton(Host.FastCLabel, () => _ = host.FastC(Window.GetWindow(this)));
            fast.Margin = new Thickness(0, 0, 10, 0);
            end.Children.Add(fast);
            end.Children.Add(sw);
            control = end;
        }
        if (Add(title, host.EverythingLine(), control, toggle, null, filter) is not null) host.RefreshEverythingCount();
    }

    /// 설정 › 정보 › 라이선스's second line: the embedded Everything is voidtools' program under its own license.
    private void EverythingLicenseRow(string filter) =>
        Add("Everything by voidtools", Tr("내장 Everything은 voidtools의 별도 프로그램입니다. MIT 라이선스와 BSD-3-Clause(PCRE)를 따릅니다.", "Built-in Everything is a separate program by voidtools, under the MIT License and BSD-3-Clause (PCRE)."),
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
