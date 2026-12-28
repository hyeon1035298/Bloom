using System.Windows.Input;

namespace Bloom.Ui.Board;

/// One tool of the bottom row: what it picks, its name, the key that picks it from the keyboard and its icon (a path in
/// an 18-unit box, drawn as lines unless `Filled`).
internal sealed record BoardToolSpec(BoardTool Tool, string Name, string Icon, Key Key = Key.None, bool Filled = false)
{
    /// The name with its key, for the tooltip.
    public string Tip => Key == Key.None ? Name : Name + " (" + Key + ")";

    /// The tools in the row's groups. The shapes are one tool here (Rect stands for the one used last), and 카드 is not
    /// a tool but a drawer (BoardToolRow puts it after 포스트잇).
    public static BoardToolSpec[][] Groups() =>
    [
        [
            new(BoardTool.Select, Tr("선택", "Select"), "M4,2.5 L4,14.5 L7.6,11.2 L10.2,15.5 L12,14.5 L9.4,10.2 L13.8,10.2 Z", Key.V, Filled: true),
            new(BoardTool.Hand, Tr("손", "Hand"), "M6,8.5 V4.5 A1,1 0 0 1 8,4.5 V8 M8,8 V3.5 A1,1 0 0 1 10,3.5 V8 M10,8 V4.5 A1,1 0 0 1 12,4.5 V9 M12,9 V6.5 A1,1 0 0 1 14,6.5 V11.5 C14,14 12,15.5 9.5,15.5 C7,15.5 5.5,14 4.5,12 L3,9.5 A1,1 0 0 1 4.7,8.5 L6,10.2 Z", Key.H),
        ],
        [
            new(BoardTool.Pen, Tr("펜", "Pen"), "M12.8,3.2 L14.8,5.2 L6.2,13.8 L3,15 L4.2,11.8 Z", Key.P),
            new(BoardTool.Highlighter, Tr("형광펜", "Marker"), "M9.5,3 L14.5,8 L8,14.5 H3.5 V10.5 Z", Key.M),
            new(BoardTool.Rect, Tr("도형", "Shape"), "M3,3 H10.5 V6.5 M3,3 V10.5 H6.5 M11.3,7.2 A4.1,4.1 0 1 1 11.2,7.2 Z"),
            new(BoardTool.Eraser, Tr("지우개", "Eraser"), "M10,3.5 L15,8.5 L9,14.5 H5 L2.5,12 Z M7.5,14.5 H14.5", Key.E),
            new(BoardTool.Laser, Tr("레이저", "Laser"), "M3,14 L11,6 M11,2.5 V4.5 M14.5,6 H12.5 M13.5,3.5 L12.2,4.8 M8.5,3.5 L9.8,4.8 M13.5,8.5 L12.2,7.2", Key.L),
        ],
        [
            new(BoardTool.Sticky, Tr("포스트잇", "Sticky"), "M3,3 H15 V11.5 L11.5,15 H3 Z M11.5,15 V11.5 H15", Key.S),
            new(BoardTool.Stamp, Tr("스탬프", "Stamp"), "M3.5,15 H14.5 M4.5,12.5 H13.5 C13.5,10.5 11.8,9.7 10.5,9.7 V7.5 C11.5,6.7 11.5,3.5 9,3.5 C6.5,3.5 6.5,6.7 7.5,7.5 V9.7 C6.2,9.7 4.5,10.5 4.5,12.5 Z"),
            new(BoardTool.PinComment, Tr("코멘트", "Comment"), "M3.5,4 H14.5 V12 H7.5 L4,15 V12 H3.5 Z", Key.C),
        ],
    ];

    public static bool IsShape(BoardTool tool) => tool is BoardTool.Rect or BoardTool.Ellipse or BoardTool.Arrow or BoardTool.Line;
}
