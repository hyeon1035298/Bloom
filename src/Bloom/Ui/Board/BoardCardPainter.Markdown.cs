using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using Bloom.Board.Core;

namespace Bloom.Ui.Board;

/// The Markdown card: how far its checklist is, then its lines as they read, drawn from a summary made once for a text.
internal sealed partial class BoardCardPainter
{
    private const int MaxPreviewLines = 40;

    /// A checklist's row, box and words when all of the card's lines have room, and when they are set closer.
    private static readonly MarkdownFit Roomy = new(30, 18, 14, 13), Close = new(23, 15, 13, 13);

    /// Someone who is writing on the card now; one heard from the share comes before the one stored on it.
    private EditingLease? LeaseOn(BoardItem item)
    {
        if (item.Markdown is not { } markdown) return null;
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (ActiveLeases?.TryGetValue(item.Id, out var heard) == true && heard.IsHeld(now)) return heard;
        return markdown.EditingBy is { } stored && stored.IsHeld(now) ? stored : null;
    }

    private MarkdownSummary SummaryOf(BoardMarkdown markdown) => summaries.GetValue(markdown.Text, Summarize);

    /// Its title, else the heading its text opens with.
    private string? MarkdownName(BoardMarkdown? markdown)
    {
        if (markdown is null) return null;
        if (markdown.Title.Trim() is { Length: > 0 } title) return title;
        return SummaryOf(markdown).Lines is [{ Kind: MarkdownLineKind.Heading } first, ..] ? first.Text : null;
    }

    private void DrawMarkdown(in CardPaint p, Rect body)
    {
        const double Edge = 14, Top = 6, Foot = 4;
        if (p.Item.Markdown is not { } markdown) return;
        var dc = p.Dc;
        double x = body.X + Edge, width = Math.Max(8, body.Width - (Edge * 2)), y = body.Y + Top;
        var summary = SummaryOf(markdown);
        if (summary.Total > 0) y += DrawProgress(p, summary, x, y, width);
        if (summary.Lines.Count == 0)
        {
            dc.DrawText(BoardPaintKit.Text(Tr("내용 없음", "Empty"), BoardPaintKit.Regular, 13, p.Tone.Faint, width), new Point(x, y));
            return;
        }

        // the heading that is already the card's name is not said again
        int from = summary.Lines[0] is { Kind: MarkdownLineKind.Heading } first && first.Text == MarkdownName(markdown) ? 1 : 0;
        double wanted = 0;
        for (int i = from; i < summary.Lines.Count; i++) wanted += summary.Lines[i].Kind == MarkdownLineKind.Task ? Roomy.Row : Close.Row;
        var fit = y + wanted <= body.Bottom - Foot ? Roomy : Close;
        for (int i = from; i < summary.Lines.Count && y < body.Bottom - (fit.Text + Foot); i++)
            y += DrawMarkdownLine(p, summary.Lines[i], fit, x, y, width);
    }

    /// What is done, how much of the whole that is, and the ruler under them; returns their height.
    private static double DrawProgress(in CardPaint p, MarkdownSummary summary, double x, double y, double width)
    {
        const double Mid = 10, RulerTop = 24, Tall = 39;
        var dc = p.Dc;
        double share = summary.Done / (double)summary.Total;
        string percent = Math.Round(share * 100).ToString(CultureInfo.CurrentCulture) + "%", count = $"{summary.Done} / {summary.Total}";
        double room = width - 10 - BoardPaintKit.Words(dc, percent, BoardPaintKit.Semi, 13, p.Tone.Ink, x + width, y + Mid, width, toLeft: true);
        double countAt = 7 + BoardPaintKit.Words(dc, Tr("완료한 일", "Done"), BoardPaintKit.Regular, 13, p.Tone.Dim, x, y + Mid, Math.Max(8, room));
        if (countAt + BoardPaintKit.SizeOf(count, BoardPaintKit.Regular, 13).Width <= room)
            BoardPaintKit.Words(dc, count, BoardPaintKit.Regular, 13, p.Tone.Faint, x + countAt, y + Mid, room);

        DrawGauge(p, share, new Point(x, y + RulerTop), width);
        return Tall;
    }

    /// GaugeBar in the board's own measures, which the zoom scales: the thin line, or a ruler's strokes lit from the left for
    /// a share of them, the ends, the half and the quarters taller.
    private static void DrawGauge(in CardPaint p, double share, Point at, double width)
    {
        const double High = 8, Low = 6, Stroke = 2, Step = 24, Thick = 4;
        var (ink, empty) = (BoardPaintKit.Fill(p.Colors.Accent), BoardPaintKit.Fill(BoardPaintKit.Mix(p.Tone.Bg, p.Tone.Ink, 0.2)));
        if (GaugeShapes.Now == GaugeShape.Line)
        {
            var line = new Rect(at.X, at.Y + ((High - Thick) / 2), width, Thick);
            p.Dc.DrawRoundedRectangle(empty, null, line, Thick / 2, Thick / 2);
            if (share > 0) p.Dc.DrawRoundedRectangle(ink, null, line with { Width = Math.Clamp(share * width, Thick, width) }, Thick / 2, Thick / 2);
            return;
        }
        int quarter = Math.Max(1, (int)Math.Round(width / Step)), last = 4 * quarter, reached = GaugeBar.Reached(share, last);
        List<Rect> lit = [], rest = [];
        for (int i = 0; i <= last; i++)
        {
            double high = i % quarter == 0 ? High : Low;
            (i <= reached ? lit : rest).Add(new Rect(at.X + (i * (width - Stroke) / last), at.Y + ((High - high) / 2), Stroke, high));
        }
        StrokeRow.Draw(p.Dc, ink, lit, Stroke / 2);
        StrokeRow.Draw(p.Dc, empty, rest, Stroke / 2);
    }

    /// One line; returns its height.
    private static double DrawMarkdownLine(in CardPaint p, MarkdownLine line, MarkdownFit fit, double x, double y, double width)
    {
        var dc = p.Dc;
        double mid = y + (fit.Row / 2);
        switch (line.Kind)
        {
            case MarkdownLineKind.Task:
                DrawCheckBox(p, new Rect(x, mid - (fit.Box / 2), fit.Box, fit.Box), line.Checked);
                double left = fit.Box + 10;
                var task = BoardPaintKit.Text(line.Text, BoardPaintKit.Regular, fit.Task, line.Checked ? p.Tone.Faint : p.Tone.Ink, Math.Max(8, width - left));
                if (line.Checked) task.SetTextDecorations(TextDecorations.Strikethrough);
                dc.DrawText(task, new Point(x + left, mid - (BoardPaintKit.SizeOf(line.Text, BoardPaintKit.Regular, fit.Task).Height / 2)));
                return fit.Row;
            case MarkdownLineKind.Bullet:
                var item = BoardPaintKit.Text(line.Text, BoardPaintKit.Regular, fit.Text, p.Tone.Dim, Math.Max(8, width - 15), 2);
                dc.DrawEllipse(BoardPaintKit.Fill(p.Tone.Faint), null, new Point(x + 5, y + 10.5), 2, 2);
                dc.DrawText(item, new Point(x + 15, y + 1.5));
                return item.Height + 5;
        }
        var text = line.Kind switch
        {
            MarkdownLineKind.Heading => BoardPaintKit.Text(line.Text, BoardPaintKit.Semi, 14, p.Tone.Ink, width),
            MarkdownLineKind.Code => BoardPaintKit.Text(line.Text, BoardPaintKit.Mono, 12, p.Tone.Dim, width),
            _ => BoardPaintKit.Text(line.Text, BoardPaintKit.Regular, fit.Text, p.Tone.Dim, width, 3),
        };
        dc.DrawText(text, new Point(x, y + 1.5));
        return text.Height + 5;
    }

    /// The box of a checklist's row, as a live card's: filled with the accent and ticked when done.
    private static void DrawCheckBox(in CardPaint p, Rect box, bool on)
    {
        double round = box.Width * 0.28;
        if (!on)
        {
            box.Inflate(-0.75, -0.75);
            p.Dc.DrawRoundedRectangle(null, BoardPaintKit.Line(BoardPaintKit.Mix(p.Tone.Bg, p.Tone.Faint, 0.75), 1.5), box, round, round);
            return;
        }
        p.Dc.DrawRoundedRectangle(BoardPaintKit.Fill(p.Colors.Accent), null, box, round, round);
        double scale = box.Width * 0.68 / BoardPaintKit.TickBox, inset = box.Width * 0.16;
        p.Dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, box.X + inset, box.Y + inset));
        p.Dc.DrawGeometry(BoardPaintKit.Fill(BoardPaintKit.InkOn(p.Colors.Accent)), null, BoardPaintKit.Tick);
        p.Dc.Pop();
    }

    private static MarkdownSummary Summarize(string text)
    {
        int done = 0, total = 0;
        bool fence = false;
        var lines = new List<MarkdownLine>();
        void Keep(MarkdownLineKind kind, string words, bool isChecked = false)
        {
            if (lines.Count < MaxPreviewLines) lines.Add(new MarkdownLine(kind, words.Length > 300 ? words[..300] : words, isChecked));
        }
        foreach (ReadOnlySpan<char> raw in text.AsSpan().EnumerateLines())
        {
            var line = raw.Trim();
            if (line.StartsWith("```") || line.StartsWith("~~~"))
            {
                fence = !fence;
                continue;
            }
            if (line.IsEmpty) continue;
            if (fence)
            {
                if (lines.Count < MaxPreviewLines) Keep(MarkdownLineKind.Code, line.ToString());
                continue;
            }
            string whole = line.ToString();
            var task = TaskPattern().Match(whole);
            if (task.Success)
            {
                bool isChecked = task.Groups[1].Value is "x" or "X";
                total++;
                if (isChecked) done++;
                if (lines.Count < MaxPreviewLines) Keep(MarkdownLineKind.Task, Plain(task.Groups[2].Value), isChecked);
                continue;
            }
            if (lines.Count >= MaxPreviewLines) continue; // the checklist is still counted to the end
            if (whole[0] == '#') Keep(MarkdownLineKind.Heading, Plain(whole.TrimStart('#').Trim()));
            else if (whole.Length > 2 && whole[0] is '-' or '*' or '+' && whole[1] == ' ') Keep(MarkdownLineKind.Bullet, Plain(whole[2..]));
            else Keep(MarkdownLineKind.Plain, Plain(whole));
        }
        return new MarkdownSummary(done, total, lines);
    }

    private static string Plain(string markdown) =>
        LinkPattern().Replace(markdown, "$1").Replace("**", "").Replace("__", "").Replace("`", "");

    [GeneratedRegex(@"^(?:[-*+]|\d{1,9}[.)])\s+\[([ xX])\](?:\s+(.*))?$")]
    private static partial Regex TaskPattern();

    [GeneratedRegex(@"!?\[([^\]]*)\]\([^)]*\)")]
    private static partial Regex LinkPattern();

    private enum MarkdownLineKind
    {
        Plain,
        Heading,
        Bullet,
        Task,
        Code,
    }

    private readonly record struct MarkdownLine(MarkdownLineKind Kind, string Text, bool Checked);

    private sealed record MarkdownSummary(int Done, int Total, List<MarkdownLine> Lines);

    /// A checklist row's height, its box and its words, and the size of the other lines.
    private readonly record struct MarkdownFit(double Row, double Box, double Task, double Text);
}
