using System;
using Bloom.Core;

namespace Bloom.App;

/// When something in the past was, as a list and a preview say it.
internal sealed partial class Engine
{
    /// At a list row's end, as short as tells the rows apart: "오늘 10:42", "어제", "12월 18일", "2025. 3. 4.".
    public static string WhenBrief(DateTime t) => t.Date == DateTime.Today ? WhenAt(t) : Day(t);

    /// Among a preview's facts, with the time on any day: "오늘 10:42", "어제 18:05", "12월 18일 09:30".
    public static string WhenAt(DateTime t) => $"{Day(t)} {t:HH:mm}";

    /// At a home row's end, in as few words as a glance needs: "방금", "3분 전", "오전 7:26", "어제", "화요일", "12월 17일".
    public static string WhenShort(DateTime t)
    {
        int days = (DateTime.Today - t.Date).Days;
        return days <= 0 || DateTime.Now - t < TimeSpan.FromHours(1) ? Ui.ToolUi.Ago(t)
            : days is > 1 and < 7 ? t.ToString("dddd", Lang.Culture)
            : Day(t);
    }

    private static string Day(DateTime t) => TimeWords.Day(t, DateTime.Today);
}
