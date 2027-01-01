using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Bloom.Core;

namespace Bloom.Ui;

internal sealed partial class SettingsView
{
    /// The times offered are this many minutes apart.
    private const int QuietStep = 30;

    /// 조용한 시간: its switch, and on the same line the start and the end while it is on.
    private void QuietRow(Settings s, string filter)
    {
        string title = Tr("조용한 시간", "Quiet Hours");
        LineWords words = Hover(Tr("이 시간에는 승인 대기만 나옵니다. 끝이 시작보다 이르면 다음 날까지입니다", "Only approval requests show during these hours. An end time before the start means the next day"));
        Says(s.QuietHours);
        if (SkipControl(title, words, filter)) return;
        var sw = Toggle(s.QuietHours, Kept(title, s.QuietHours, v =>
        {
            s.QuietHours = v;
            RebuildSoon(); // the times show only with it on
        }, alone: true), out var flip);
        var end = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (s.QuietHours)
        {
            var to = Theme.Label("–", 13, Theme.P.TextFaint);
            to.Margin = new Thickness(8, 0, 8, 0);
            to.VerticalAlignment = VerticalAlignment.Center;
            var last = QuietTime(Tr("끝", "End"), s.QuietTo, Kept<int>(title, s.QuietTo, v => s.QuietTo = v));
            last.Margin = new Thickness(0, 0, 16, 0);
            end.Children.Add(QuietTime(Tr("시작", "Start"), s.QuietFrom, Kept<int>(title, s.QuietFrom, v => s.QuietFrom = v)));
            end.Children.Add(to);
            end.Children.Add(last);
        }
        end.Children.Add(sw);
        TakesPress(sw, flip);
        Add(title, words, end, flip, null, filter);
    }

    /// A time of the day as the language writes it, from a list. One set elsewhere between two of the list's is in it too.
    private Dropdown QuietTime(string name, int value, Action<int> set)
    {
        var inv = CultureInfo.InvariantCulture;
        var times = Enumerable.Range(0, QuietHours.Day / QuietStep).Select(i => i * QuietStep).Append(value).Distinct().Order();
        var list = new Dropdown([.. times.Select(m => (m.ToString(inv), DateTime.Today.AddMinutes(m).ToString("t", Lang.Culture), (string?)null))], value.ToString(inv), onLine: true) { Named = name };
        list.Picked += v =>
        {
            set(int.Parse(v, inv));
            Settings.Save();
        };
        list.TakeKeyboard();
        dropdowns.Add(list);
        return list;
    }
}
