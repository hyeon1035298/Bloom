using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Serialization;

namespace Bloom.Core;

/// How often and how recently each item was opened; drives the ranking boost and "최근".
internal sealed class Usage
{
    public sealed class Entry
    {
        public int Count { get; set; }
        public long Last { get; set; }
    }

    public Dictionary<string, Entry> Items { get; set; } = new();

    /// The most opened apps as the home has them today; null: never asked for.
    public OftenOrder? Often { get; set; }

    [JsonIgnore] private static Saver? saver;
    [JsonIgnore] public static Usage Current { get; private set; } = new();

    public static void Load()
    {
        saver?.Dispose();
        Current = Json.Load<Usage>(Paths.In("usage.json"));
        saver = Saver.ForJson(Paths.In("usage.json"), () => Current, 1500);
    }

    public static void Touch(string id)
    {
        if (string.IsNullOrEmpty(id)) return;
        if (!Current.Items.TryGetValue(id, out var e)) Current.Items[id] = e = new Entry();
        e.Count++;
        e.Last = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        saver?.Touch();
    }

    public static void Forget(string id)
    {
        if (!Current.Items.Remove(id)) return;
        Current.Often?.Forget(id);
        saver?.Touch();
    }

    /// What was opened under an old id of `moved` counts under its new one.
    public static void Rekey(IReadOnlyDictionary<string, string> moved)
    {
        bool any = false;
        foreach (var (from, to) in moved)
        {
            if (!Current.Items.Remove(from, out var e)) continue;
            if (Current.Items.TryGetValue(to, out var had)) (had.Count, had.Last) = (had.Count + e.Count, Math.Max(had.Last, e.Last));
            else Current.Items[to] = e;
            Current.Often?.Rekey(from, to);
            any = true;
        }
        if (any) saver?.Touch();
    }

    /// 설정 > 데이터 > 최근 사용: every count and time goes, so the ranking starts over.
    public static void Clear()
    {
        Current.Items.Clear();
        Current.Often = null;
        saver?.Touch();
    }

    /// The first `count` of `apps`, the ids of those that can be shown, by how often and how lately they were opened, in
    /// the order of the day (OftenOrder). Those never opened are left out.
    public static IEnumerable<string> MostOpened(IEnumerable<string> apps, int count)
    {
        var can = apps.Where(id => Boost(id) > 0).ToHashSet();
        var ranked = can.OrderByDescending(Boost).ThenByDescending(id => Current.Items[id].Last);
        var order = OftenOrder.Of(DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Current.Often, can, ranked, count);
        if (order != Current.Often)
        {
            Current.Often = order;
            saver?.Touch();
        }
        return order.Shown(can, count);
    }

    public static void Save() => saver?.Touch();

    /// 0…~70: frequency (log) plus a recency step.
    public static int Boost(string id)
    {
        if (!Current.Items.TryGetValue(id, out var e) || e.Count == 0) return 0;
        double ageDays = (DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - e.Last) / 86_400_000.0;
        double recency = ageDays < 1 ? 24 : ageDays < 7 ? 14 : ageDays < 30 ? 6 : 0;
        return (int)Math.Round(16 * Math.Log(1 + e.Count) + recency);
    }

    public static void Flush() => saver?.Flush();
}
