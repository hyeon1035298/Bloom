using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Bloom.Ui;

/// Text in 실험 채팅 that grows as an AI writes it (a file of a thousand lines and more): kept in blocks of BlockLines
/// lines, so a piece that comes lays out only the last block again, not the whole text. Code keeps its lines (no wrap,
/// cut at the column's edge); thinking wraps.
internal sealed class LabChatText : StackPanel
{
    /// Lines in one block before the next starts.
    private const int BlockLines = 40;

    private readonly bool code;
    private readonly double size;
    private readonly Brush ink;
    private readonly StringBuilder last = new();
    private TextBlock? block;
    private int blockLines, breaks;
    private bool open;

    public LabChatText(bool code, double size, Brush ink)
    {
        this.code = code;
        this.size = size;
        this.ink = ink;
    }

    /// The lines so far (a last line without its break counts).
    public int Lines => breaks + (open ? 1 : 0);

    /// Characters so far.
    public int Length { get; private set; }

    /// "1,180줄".
    public static string LinesLabel(int lines) => Tr($"{lines.ToString("N0", Culture)}줄", $"{lines.ToString("N0", Culture)} lines");

    /// The lines of `text` as Lines counts them.
    public static int CountLines(string text) => text.Length == 0 ? 0 : text.Count(c => c == '\n') + (text[^1] == '\n' ? 0 : 1);

    public void Append(string piece)
    {
        if (piece.Length == 0) return;
        Length += piece.Length;
        open = piece[^1] != '\n';
        int start = 0;
        while (start < piece.Length)
        {
            int nl = piece.IndexOf('\n', start);
            if (nl < 0)
            {
                last.Append(piece, start, piece.Length - start);
                break;
            }
            last.Append(piece, start, nl - start);
            if (++blockLines >= BlockLines)
            {
                Show();
                block = null;
                last.Clear();
                blockLines = 0;
            }
            else last.Append('\n');
            breaks++;
            start = nl + 1;
        }
        Show();
    }

    /// The last block shows what it holds (a new block is made for it when the one before filled).
    private void Show()
    {
        if (block is null)
        {
            if (last.Length == 0) return;
            block = Theme.T("", size, ink, Theme.Regular, false);
            block.TextWrapping = code ? TextWrapping.NoWrap : TextWrapping.Wrap;
            block.TextTrimming = TextTrimming.None;
            if (code)
            {
                block.FontFamily = Theme.Mono;
                block.LineHeight = size * 1.55;
            }
            else block.LineHeight = size * 1.6;
            Children.Add(block);
        }
        // a break at the end shows once the next line comes, not as an empty line under the text
        block.Text = last.Length > 0 && last[^1] == '\n' ? last.ToString(0, last.Length - 1) : last.ToString();
    }
}
