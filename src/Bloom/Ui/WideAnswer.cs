using System.Windows;

namespace Bloom.Ui;

/// How a conversation is drawn, in the launcher across its whole width and in the chat window (ChatView,
/// Markdown.Wide.cs): larger text, open tables with a line under each row, and bars for a column of percentages.
internal static class WideAnswer
{
    /// The text's size; its lines are 24 apart, and a paragraph's room under it is After.
    public const double TextSize = 15, After = 10;

    /// The conversation from the launcher's edges: at the left clear of the tab that opens the earlier ones (PastChats).
    public static readonly Thickness Around = new(64, 18, 28, 18);

    /// A question: its lines' height, the room round its words (their line box sits low in it, so more over them than
    /// under, and they bring a little room after them) and its corners, the one toward its answer sharper.
    public const double QuestionLine = 22;
    public static readonly Thickness QuestionPad = new(14, 8, 14 - ReadText.FitRoom, 6);
    public static CornerRadius QuestionCorners => Radii.Block with { BottomRight = Radii.Key.BottomRight };

    /// A question asked with one picture has it at the left of its words: its size at most, the gap to them, and the room
    /// round both.
    public const double ThumbWide = 132, ThumbTall = 96, ThumbGap = 14;
    public static readonly Thickness ThumbPad = new(14, 8, 14 - ReadText.FitRoom, 8);

    /// The corners of that picture.
    public static CornerRadius ThumbCorners => Radii.Control(ThumbTall);

    /// A card under an answer's words, and the line of what was read and run, right under whose answer it is.
    public const double CardAbove = 14, FoldAbove = 4;

    /// The room under a question, and under an answer before the next question.
    public const double QuestionAfter = 12, AnswerAfter = 18;

    /// Whose answer it is: the AI's mark, the gap to its name, the name, and the room under the line.
    public const double WhoMark = 14, WhoGap = 8, WhoText = 13, WhoAfter = 4;

    /// The copy button under an answer: its height, its icon and words, and the room round and between them.
    public const double CopyHeight = 30, CopyGlyph = 13, CopyText = 12.5, CopyGap = 7;
    public static Thickness CopyPad => new(9, 0, 11, 0);

    /// An icon alone that copies (a code block's, an earlier answer's), and the area it is pressed on.
    public const double CopyIconSize = 14, CopyArea = 28;

    /// A code block: its text and lines, and the room inside, over and under it.
    public const double CodeText = 14, CodeLine = 20;
    public static readonly Thickness CodePad = new(16, 11, 16, 11);
    public const double CodeAbove = 2, CodeBelow = 12;

    /// A table: the room over and under it, its heads' text and line, a row's height with its line, and between columns.
    public const double TableAbove = 2, TableBelow = 14, HeadText = 12.5, HeadLine = 17, HeadHeight = 26, RowHeight = 36, ColumnGap = 20;

    /// A table with bars: the least width of a column of words and of numbers, and how wide the columns beside the bars
    /// may be together before the bars have no room and the table is drawn without them.
    public const double WordsColumn = 90, NumbersColumn = 60, BesideBars = 420;
}
