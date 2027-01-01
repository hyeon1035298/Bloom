using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.Core;

namespace Bloom.Ui;

/// Chat answers (and 새 소식) drawn from Markdown: the blocks Core\MdModel.cs reads — headings, paragraphs, lists,
/// checklists (drawn only), quotes, rules, pipe tables, fenced code (with a copy button), **bold**, *italic*, `code`,
/// ~~strike~~, links — as one document per answer, so text can be dragged over and copied anywhere in it
/// (Controls\ReadText.cs). Korean words are kept together when lines wrap (display only; copying leaves the joiners out).
/// The panes (메모, 문서) draw the same blocks themselves (MdView).
internal static partial class Markdown
{
    /// One rendering's settings, handed down the blocks. `wide`: the look across the launcher's width, else the usual.
    private sealed class Ctx(Action<string> openLink, MdMetrics m, bool wide)
    {
        public readonly Action<string> OpenLink = openLink;
        public readonly MdMetrics M = m;
        public readonly bool Wide = wide;
        public double Size => M.Size;
        public double After => Wide ? WideAnswer.After : M.After;
        public (double Top, double Bottom) AroundCode => Wide ? (WideAnswer.CodeAbove, WideAnswer.CodeBelow) : M.Around;
    }

    /// The whole answer as one selectable document: drag across paragraphs, lists and tables to copy.
    /// With `stream` (an answer still being written), the document it keeps comes back with only its changed blocks
    /// made again (Stream). `wide`: drawn across the launcher's width, at that look's own size.
    public static ReadText Render(string md, Action<string> openLink, double size = 14, MarkdownStream? stream = null, bool wide = false)
    {
        if (wide) size = WideAnswer.TextSize;
        var ctx = new Ctx(openLink, new MdMetrics(size, false), wide);
        if (stream is not null) return Stream(md, ctx, stream);
        var blocks = MdParser.Parse(md, false, false);
        var doc = ReadText.Doc(size);
        if (wide) doc.Foreground = Theme.P.TextStill;
        Blocks(blocks, ctx, doc.Blocks);
        if (doc.Blocks.LastBlock is { } last) last.Margin = new Thickness(last.Margin.Left, last.Margin.Top, last.Margin.Right, 0);
        return new ReadText(doc);
    }

    /// The same in pieces to put one under another (바뀐 점), each made when it is asked for: a paragraph that is one
    /// picture, ![alt](src), is the element `picture` makes of it (its link, [![alt](src)](url), in the span), and what is
    /// written between two of those is one document, where any other picture, or one `picture` makes nothing of, is its alt
    /// text. In one document for all, a picture's place that grows when the picture comes would have all the text after it
    /// laid out again. A long document comes a few blocks at a time, the same one again with more in it: only what is new
    /// is laid out then.
    public static IEnumerable<FrameworkElement> Pieces(string md, Action<string> openLink, Func<MdSpan, FrameworkElement?> picture, double size = 14)
    {
        const int Few = 4; // laid out well within a tenth of a second
        static MdSpan? Alone(MdBlock b) => b.Kind == MdKind.Paragraph && b.Spans is [{ Kind: MdSpanKind.Picture } only] ? only : null;
        var ctx = new Ctx(openLink, new MdMetrics(size, false), false);
        var blocks = MdParser.Parse(md, false, true);
        ReadText? text = null;
        for (int i = 0, few; i < blocks.Count; i += few)
        {
            few = 1;
            if (Alone(blocks[i]) is { } span && picture(span) is { } shown)
            {
                // a document leaves out the room under its last block
                shown.Margin = new Thickness(0, text?.Document.Blocks.LastBlock.Margin.Bottom ?? 0, 0, ctx.After * 1.5);
                text = null;
                yield return shown;
                continue;
            }
            while (few < Few && i + few < blocks.Count && Alone(blocks[i + few]) is null) few++;
            text ??= new ReadText(ReadText.Doc(size));
            Blocks(blocks.GetRange(i, few), ctx, text.Document.Blocks);
            yield return text;
        }
    }

    /// An answer that grows with every few words: its kept document, rebuilt from the first top-level block whose Key
    /// changed. Blocks makes exactly one document block per top-level MdBlock from that MdBlock alone, and the Key holds
    /// everything an MdBlock is read from (its source lines and what its place gave it: first, numbering, end of a
    /// list), so a kept block is the one a new rendering would make. A table or list still growing, or a fence not yet
    /// closed, changes its Key and is made again.
    private static ReadText Stream(string md, Ctx ctx, MarkdownStream s)
    {
        if (s.View is null || s.Size != ctx.Size || s.View.Document.Blocks.Count != s.Keys.Count)
        {
            s.View = new ReadText(ReadText.Doc(ctx.Size));
            s.Size = ctx.Size;
            s.Keys.Clear();
            s.Last = null;
        }
        md = md.Replace("\r\n", "\n");
        if (s.Keys.Count == 0 || !md.StartsWith(s.Source, StringComparison.Ordinal)) s.Kept = s.Start = 0;
        s.Source = md;
        string[] lines = md[s.Start..].Split('\n');
        var blocks = MdParser.ParseLines(lines, false, false);
        if (s.Kept > 0) blocks[0].First = false;
        bool growing = lines[^1].Length > 0; // its last line is
        var doc = s.View.Document;
        if (ctx.Wide) doc.Foreground = Theme.P.TextStill; // the kept blocks too, in another theme
        if (s.Last is { } was) was.Margin = s.LastMargin; // no longer necessarily the last
        int same = 0;
        for (int i = 0; i < blocks.Count; i++)
        {
            string key = Key(blocks[i], lines);
            if (growing && i == blocks.Count - 1) key += "\0"; // ended, the same line can be drawn another way (WideTable)
            int at = s.Kept + i;
            if (at == s.Keys.Count) s.Keys.Add(key);
            else if (same == i && s.Keys[at] == key) same++;
            else s.Keys[at] = key;
        }
        int count = s.Kept + blocks.Count;
        if (count < s.Keys.Count) s.Keys.RemoveRange(count, s.Keys.Count - count);
        while (doc.Blocks.Count > s.Kept + same) doc.Blocks.Remove(doc.Blocks.LastBlock);
        Blocks(blocks.GetRange(same, blocks.Count - same), ctx, doc.Blocks, growing);
        if (doc.Blocks.Count != count)
        {
            // not one block each after all: the whole answer anew, this time and every time after
            doc.Blocks.Clear();
            Blocks(MdParser.Parse(md, false, false), ctx, doc.Blocks, growing);
            s.Keys.Clear();
        }
        else
        {
            // Not a blank inside a fence or a list: both neighbours must already be separate blocks.
            for (int i = blocks.Count - 1; i > 0; i--)
            {
                if (blocks[i - 1].End >= blocks[i].Line) continue;
                for (int line = 0; line < blocks[i].Line; line++) s.Start += lines[line].Length + 1;
                s.Kept += i;
                break;
            }
        }
        s.Last = doc.Blocks.LastBlock;
        if (s.Last is { } last)
        {
            s.LastMargin = last.Margin;
            last.Margin = new Thickness(last.Margin.Left, last.Margin.Top, last.Margin.Right, 0);
        }
        return s.View;
    }

    /// What a top-level block is made from: its kind, what its place in the text gave it, and its source lines.
    private static string Key(MdBlock b, string[] lines)
    {
        int from = Math.Clamp(b.Line, 0, lines.Length), to = Math.Clamp(b.End, from, lines.Length);
        return $"{b.Kind}|{b.First}|{b.ListEnd}|{b.Marker}|{b.Done}|{b.Indent}|{b.Level}\n{string.Join('\n', lines, from, to - from)}";
    }

    /// `growing`: the last line of the last of them is still being written.
    private static void Blocks(List<MdBlock> blocks, Ctx ctx, BlockCollection into, bool growing = false)
    {
        var m = ctx.M;
        foreach (var b in blocks)
        {
            switch (b.Kind)
            {
                case MdKind.Code:
                    var (codeTop, codeBottom) = ctx.AroundCode;
                    into.Add(new BlockUIContainer(ctx.Wide ? WideCode(b.Code, b.Lang) : CodeBlock(b.Code, b.Lang, ctx)) { Margin = new Thickness(0, codeTop, 0, codeBottom) });
                    break;
                case MdKind.Heading:
                    var h = ReadText.Paragraph(m.HeadingSize(b.Level), Theme.Semi);
                    var (top, bottom) = m.HeadingAround(b.Level, b.First);
                    h.Margin = new Thickness(0, top, 0, bottom);
                    Inline(b.Spans, h.Inlines, ctx);
                    into.Add(h);
                    break;
                case MdKind.Rule:
                    var (ruleTop, ruleBottom) = m.RuleAround;
                    into.Add(new BlockUIContainer(new SmoothBorder { Height = 1, Background = Theme.P.Line }) { Margin = new Thickness(0, ruleTop, 0, ruleBottom) });
                    break;
                case MdKind.Table:
                    into.Add(ctx.Wide ? WideTable(b, ctx, growing && ReferenceEquals(b, blocks[^1])) : Table(b, ctx));
                    break;
                case MdKind.Quote:
                    var section = new Section
                    {
                        BorderBrush = Theme.P.Line,
                        BorderThickness = new Thickness(MdMetrics.QuoteBar, 0, 0, 0),
                        Padding = new Thickness(MdMetrics.QuoteLeft, MdMetrics.QuoteTop, 0, MdMetrics.QuoteBottom),
                        Margin = new Thickness(0, 0, 0, ctx.After),
                    };
                    Blocks(b.Children, ctx, section.Blocks, growing && ReferenceEquals(b, blocks[^1]));
                    if (section.Blocks.LastBlock is { } lastQ) lastQ.Margin = new Thickness(lastQ.Margin.Left, lastQ.Margin.Top, lastQ.Margin.Right, 0);
                    into.Add(section);
                    break;
                case MdKind.Item:
                    double left = m.IndentOf(b.Indent);
                    var item = b.Done is { } done
                        ? TaskItem(done, left, ctx)
                        : Item(Theme.T(b.Marker, ctx.Size, Theme.P.TextFaint, Theme.Regular, false), m.MarkerWidth(char.IsDigit(b.Marker[0])), left, ctx);
                    item.Margin = new Thickness(item.Margin.Left, 0, 0, m.ItemAfter(b.ListEnd));
                    Inline(b.Spans, item.Inlines, ctx);
                    into.Add(item);
                    break;
                default:
                    var para = ReadText.Paragraph(ctx.Size, Theme.Regular);
                    para.Margin = new Thickness(0, 0, 0, ctx.After);
                    Inline(b.Spans, para.Inlines, ctx);
                    into.Add(para);
                    break;
            }
        }
    }

    /// One list item: the marker (a line of text's height) in a column of its own (`width`), the text hanging beside it
    /// when it wraps.
    private static Paragraph Item(FrameworkElement mark, double width, double indent, Ctx ctx)
    {
        double size = ctx.Size;
        var p = ReadText.Paragraph(size, Theme.Regular);
        p.Margin = new Thickness(indent + width, 0, 0, 0);
        p.TextIndent = -width;
        mark.Width = width;
        // an inline element sits on the baseline by its bottom edge: the part under the marker's own baseline hangs below
        mark.Margin = new Thickness(0, 0, 0, -(Theme.Sans.LineSpacing - Theme.Sans.Baseline) * size);
        p.Inlines.Add(new InlineUIContainer(mark) { BaselineAlignment = BaselineAlignment.Baseline });
        return p;
    }

    /// A checklist item: a box in the marker's column, ticked for [x] (its text dimmed); in a chat answer it is only
    /// drawn (the panes' boxes take clicks: MdView).
    private static Paragraph TaskItem(bool done, double indent, Ctx ctx)
    {
        double size = ctx.Size, s = ctx.M.BoxSide;
        var box = new SmoothBorder
        {
            Width = s,
            Height = s,
            CornerRadius = new CornerRadius(ctx.M.BoxRadius),
            BorderThickness = new Thickness(MdMetrics.BoxStroke),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Background = done ? Theme.P.Accent : Brushes.Transparent,
            BorderBrush = done ? Theme.P.Accent : Theme.P.TextFaint,
        };
        // over the box rather than in it: the glyph's line is taller than the box and would be cut off there
        var tick = Theme.Glyph(Search.G.Check, ctx.M.TickSize, Theme.P.AccentInk);
        tick.Width = s;
        tick.LineHeight = double.NaN; // not the paragraph's, which it would take through the document
        tick.TextAlignment = TextAlignment.Center;
        tick.HorizontalAlignment = HorizontalAlignment.Left;
        tick.Visibility = done ? Visibility.Visible : Visibility.Hidden;
        // the whole spot in the column, a line of text high
        var spot = new Grid { Height = Theme.Sans.LineSpacing * size, Background = Brushes.Transparent, Children = { box, tick } };
        var p = Item(spot, ctx.M.BoxColumn, indent, ctx);
        if (done) p.Foreground = Theme.P.TextDim;
        return p;
    }

    /// Fenced code: monospace on its own tint, with 복사 for all of it. It is drawn as a plain TextBlock and becomes
    /// selectable (a ReadText, laid out the same) when the mouse first comes over it: a text box of its own inside the
    /// answer's costs about 20 KB of memory, which most code blocks are never dragged over to need.
    private static SmoothBorder CodeBlock(string code, string lang, Ctx ctx)
    {
        var grid = new Grid();
        var holder = CodeText(code, ctx.M.CodeSize, ctx.M.CodeLine);
        holder.Margin = new Thickness(0, lang.Length > 0 ? MdMetrics.LabelGap : 0, 0, 0);
        grid.Children.Add(holder);
        if (lang.Length > 0)
        {
            var l = Theme.T(lang, MdMetrics.LabelSize, Theme.P.TextFaint, Theme.Regular);
            l.VerticalAlignment = VerticalAlignment.Top;
            l.HorizontalAlignment = HorizontalAlignment.Left;
            grid.Children.Add(l);
        }
        var copyText = Theme.T(Tr("복사", "Copy"), MdMetrics.LabelSize, Theme.P.TextDim, Theme.Regular, false);
        Action press = null!;
        var copy = new InvokeBorder(() => press())
        {
            Child = copyText,
            Padding = new Thickness(MdMetrics.CopyPadX, MdMetrics.CopyPadTop, MdMetrics.CopyPadX, MdMetrics.CopyPadBottom),
            Role = () => Radii.Key,
            Background = Theme.P.Key,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Cursor = Cursors.Hand,
            Margin = new Thickness(0, -MdMetrics.CopyOutTop, -MdMetrics.CopyOutRight, 0),
        };
        AutomationProperties.SetName(copy, Tr("복사", "Copy"));
        copy.TakePointer();
        press = CopyOnPress(copy, code, done => copyText.Text = done ? Tr("복사 완료", "Copied") : Tr("복사", "Copy"));
        grid.Children.Add(copy);
        return new SmoothBorder
        {
            Background = Theme.P.Code,
            Role = () => Radii.Block,
            Padding = new Thickness(MdMetrics.CodeLeft, MdMetrics.CodeTop, MdMetrics.CodeRight, MdMetrics.CodeBottom),
            Child = grid,
        };
    }

    /// A code block's text: plain until the mouse first comes over it, then selectable (CodeBlock says why).
    private static Border CodeText(string code, double size, double lineHeight)
    {
        var holder = new Border
        {
            Background = Brushes.Transparent, // the mouse finds it between the lines too
            Child = new TextBlock { Text = code, FontFamily = Theme.Mono, FontSize = size, Foreground = Theme.P.Text, TextWrapping = TextWrapping.Wrap, LineHeight = lineHeight },
        };
        holder.MouseEnter += Selectable;
        void Selectable(object sender, MouseEventArgs e)
        {
            holder.MouseEnter -= Selectable;
            var p = new Paragraph(new Run(code)) { FontFamily = Theme.Mono, FontSize = size, LineHeight = lineHeight, Margin = new Thickness(0) };
            holder.Child = new ReadText(ReadText.Doc(size, p));
        }
        return holder;
    }

    /// A press on `button` copies `code`; `show` is told that it was, and again once that has been seen for a moment.
    /// Returned is what the press does, for the keyboard and a screen reader.
    private static Action CopyOnPress(SmoothBorder button, string code, Action<bool> show)
    {
        DispatcherTimer? copied = null; // one per button: a second click shows 복사 완료 for the whole time again
        button.Unloaded += (_, _) =>
        {
            if (copied?.IsEnabled != true) return;
            copied.Stop();
            show(false);
        };
        return Press;

        void Press()
        {
            if (!Search.Launch.Copy(code))
            {
                copied?.Stop();
                show(false);
                CopyFailed(button);
                return;
            }
            show(true);
            Announcements.Say(button, Tr("복사 완료", "Copied"), "copy");
            if (copied is null)
            {
                var t = new DispatcherTimer { Interval = MdMetrics.CopiedFor };
                t.Tick += (_, _) =>
                {
                    t.Stop();
                    show(false);
                };
                copied = t;
            }
            copied.Stop();
            copied.Start();
        }
    }

    /// A code block's 복사 that couldn't have the clipboard (another app kept holding it): the conversation or pane
    /// `from` sits in says so.
    internal static void CopyFailed(DependencyObject from) => Toast(from, Search.Launch.Copied(false, ""));

    internal static void Toast(DependencyObject from, string text)
    {
        for (DependencyObject? d = VisualTreeHelper.GetParent(from); d is not null; d = VisualTreeHelper.GetParent(d))
            if (d is IComposerHost host)
            {
                host.ShowToast(text);
                return;
            }
    }

    private static Table Table(MdBlock t, Ctx ctx)
    {
        var m = ctx.M;
        var (top, bottom) = m.Around;
        var table = new Table { CellSpacing = 0, Margin = new Thickness(0, top, 0, bottom) };
        var group = new TableRowGroup();
        table.RowGroups.Add(group);
        var widths = new double[t.Cols];
        for (int r = 0; r < t.Rows.Count; r++)
        {
            var row = new TableRow();
            for (int c = 0; c < t.Cols; c++)
            {
                var p = ReadText.Paragraph(m.CellSize, r == 0 ? Theme.Semi : Theme.Regular);
                p.Margin = new Thickness(0);
                p.LineHeight = m.CellLine;
                if (c < t.Rows[r].Count) Inline(t.Rows[r][c], p.Inlines, ctx);
                widths[c] += Width(p.Inlines);
                var cell = new TableCell(p) { Padding = new Thickness(MdMetrics.CellX, MdMetrics.CellY, MdMetrics.CellX, MdMetrics.CellY), BorderBrush = Theme.P.Line, BorderThickness = new Thickness(0, 0, 0, 1) };
                if (r == 0) cell.Background = Theme.P.Tile; // the header row on a faint tint
                row.Cells.Add(cell);
            }
            group.Rows.Add(row);
        }
        foreach (double share in MdParser.ColumnShares(widths)) table.Columns.Add(new TableColumn { Width = new GridLength(share, GridUnitType.Star) });
        return table;
    }

    /// A block's inlines as wide as they are drawn on one line, each run in its own font, size and weight (code's mono, a
    /// bold word). The font of the text is set on the view, which a block still being made is not in.
    private static double Width(InlineCollection inlines)
    {
        double w = 0;
        foreach (var inline in inlines)
        {
            if (inline is Span span) w += Width(span.Inlines);
            else if (inline is Run { Text.Length: > 0 } run)
            {
                bool own = DependencyPropertyHelper.GetValueSource(run, TextElement.FontFamilyProperty).BaseValueSource != BaseValueSource.Default;
                w += TextWidth.Of(run.Text, run.FontSize, new Typeface(own ? run.FontFamily : Theme.Sans, run.FontStyle, run.FontWeight, run.FontStretch));
            }
        }
        return w;
    }

    // ── inline ──────────────────────────────────────────────────────────────────────────────────

    /// A block's spans as inlines: styled runs (Korean kept together on wrap), line breaks, and each link's spans in one
    /// Hyperlink.
    private static void Inline(List<MdSpan> spans, InlineCollection into, Ctx ctx)
    {
        Hyperlink? link = null;
        MdLink? linkOf = null;
        foreach (var s in spans)
        {
            System.Windows.Documents.Inline inline;
            if (s.Kind == MdSpanKind.Break) inline = new LineBreak();
            else if (s.Kind == MdSpanKind.Picture) inline = new Run(Hangul.KeepAll(s.Text)); // one not drawn: its alt text
            else if ((s.Style & MdStyle.Code) != 0) inline = Code(s.Text, ctx.M.CodeSize);
            else inline = new Run(Hangul.KeepAll(s.Text));
            if ((s.Style & MdStyle.Bold) != 0) inline.FontWeight = ctx.Wide ? Theme.Semi : FontWeights.Bold;
            if ((s.Style & MdStyle.Italic) != 0) inline.FontStyle = FontStyles.Italic;
            if ((s.Style & MdStyle.Strike) != 0) inline.TextDecorations = TextDecorations.Strikethrough;
            if (s.Link is null)
            {
                link = null;
                into.Add(inline);
                continue;
            }
            if (link is null || linkOf != s.Link)
            {
                link = Link(s.Link.Url, ctx.OpenLink);
                linkOf = s.Link;
                into.Add(link);
                // A Hyperlink gets its own system colour by default, even when the surrounding line changes.
                link.SetBinding(TextElement.ForegroundProperty, new System.Windows.Data.Binding(nameof(TextElement.Foreground)) { Source = link.Parent });
            }
            link.Inlines.Add(inline);
        }
    }

    /// How wide inline code's padding is each side, against a figure space of the code's font: a full one read as a word
    /// space before the text that follows ("견적서_1007.pdf 를").
    private const double CodePadScale = 0.35;

    /// Inline code as drawn: a narrow padding each side that no line break parts from it (Hangul.CodePad at a small
    /// size), and in a long one a chance to break where MdParser.CodeBreakAfter allows (BreakHint; copied as written:
    /// Hangul.Unjoin).
    private static Span Code(string code, double size)
    {
        var sb = new StringBuilder(code.Length + 8);
        for (int k = 0; k < code.Length; k++)
        {
            sb.Append(code[k]);
            if (MdParser.CodeBreakAfter(code, k)) sb.Append(Hangul.BreakHint);
        }
        Run Pad() => new(Hangul.CodePad.ToString()) { FontSize = size * CodePadScale };
        var span = new Span { FontFamily = Theme.Mono, FontSize = size, Background = Theme.P.Code };
        span.Inlines.Add(Pad());
        span.Inlines.Add(new Run(sb.ToString()));
        span.Inlines.Add(Pad());
        return span;
    }

    private static Hyperlink Link(string url, Action<string> openLink)
    {
        // the target as a tooltip: a link's text can name one place and go to another
        var h = new Hyperlink { TextDecorations = Theme.LinkLine(false), Cursor = Cursors.Hand, ToolTip = url };
        h.Click += (_, _) => openLink(url);
        h.MouseEnter += (_, _) => h.TextDecorations = Theme.LinkLine(true);
        h.MouseLeave += (_, _) => h.TextDecorations = Theme.LinkLine(false);
        return h;
    }
}
