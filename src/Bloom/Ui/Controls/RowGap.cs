using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Bloom.Ui;

/// The row in hand follows the pointer. Measure against the resting places, never the opening gap, so a still
/// pointer cannot send a neighbour back and forth. After the list is rebuilt, match the new rows by key.
internal sealed class RowGap(FrameworkElement space, List<(Row row, string key)> rows, Row held)
{
    private sealed class Line
    {
        public readonly MotionTrack Track = new();
        public readonly TranslateTransform Shift = new();
        public double Target;
        public double Top;
    }

    private readonly Dictionary<string, Line> lines = [];
    private readonly int from = rows.FindIndex(r => r.row == held);
    private readonly double scale = VisualTreeHelper.GetDpi(space).DpiScaleY * Theme.Scale;
    private int before = -1;

    public int Follow(double pointer, double travel)
    {
        if (before < 0)
        {
            held.Lifted = true;
            Panel.SetZIndex(held, 1);
        }
        int to = rows.Count;
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i].row;
            if (pointer < Top(row) + row.ActualHeight / 2)
            {
                to = i;
                break;
            }
        }
        if (before != to)
        {
            before = to;
            for (int i = 0; i < rows.Count; i++)
            {
                var (row, key) = rows[i];
                if (row == held) continue;
                double shift = i >= to && i < from ? Top(rows[i + 1].row) - Top(row) :
                    i > from && i < to ? Top(rows[i - 1].row) - Top(row) : 0;
                if (shift == 0 && !lines.ContainsKey(key)) continue;
                var line = Get(row, key);
                if (line.Target == shift) continue;
                line.Target = shift;
                line.Track.Settle(row, line.Shift.Y - shift, d => line.Shift.Y = Math.Round((shift + d) * scale) / scale);
            }
        }
        Get(held, rows[from].key).Shift.Y = travel;
        return to;
    }

    private Line Get(Row row, string key)
    {
        if (lines.TryGetValue(key, out var line)) return line;
        lines[key] = line = new Line();
        line.Shift.Y = row.RenderTransform.Value.OffsetY;
        row.RenderTransform = line.Shift;
        return line;
    }

    private double Top(Row row) => row.TranslatePoint(default, space).Y - row.RenderTransform.Value.OffsetY;

    public void Release()
    {
        held.Lifted = false;
        Panel.SetZIndex(held, 0);
        foreach (var (row, key) in rows)
        {
            if (!lines.TryGetValue(key, out var line)) continue;
            line.Top = space.IsAncestorOf(row) ? row.TranslatePoint(default, space).Y : double.NaN;
            line.Track.Stop();
            row.RenderTransform = Transform.Identity;
        }
    }

    public void Land(IEnumerable<(Row row, string key)>? next = null)
    {
        if (!Motion.Moves || !space.IsVisible) return;
        space.UpdateLayout();
        foreach (var (row, key) in next ?? rows)
        {
            if (!lines.TryGetValue(key, out var line) || !double.IsFinite(line.Top) || !space.IsAncestorOf(row)) continue;
            double offset = line.Top - Top(row);
            if (Math.Abs(offset) < 0.5) continue;
            row.RenderTransform = line.Shift;
            line.Track.MoveFrom(row, line.Shift, new Vector(0, offset));
        }
    }
}
