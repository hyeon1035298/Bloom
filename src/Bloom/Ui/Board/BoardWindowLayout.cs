using System;

namespace Bloom.Ui.Board;

/// How a board window's width is shared out: the left side (the board list and the outline), the board, the chat
/// column at the right. A narrow window takes from the left side first, then from the column; when the board would still
/// have less than BoardMin the left side steps aside while the column is open. These are the widths shown: the ones the
/// user chose are never changed by them.
internal readonly record struct BoardWindowLayout(double Side, double Chat, bool SideAside)
{
    public const double SideWide = 320, SideMin = 240;

    public const double ChatMin = 300, ChatMax = 640;

    /// The least the board keeps before the left side steps aside.
    public const double BoardMin = 360;

    /// The room round the board and between it and the columns beside it, where the style lays each on a plate of its own
    /// (StyleBands.Card); it is taken from their widths. 0 where they meet at a line.
    public static double Air => StyleForm.Now.Bands.Card ? GlassFrame.CardEdge : 0;

    /// `total`: the window's content width; `sideOpen`: the left side is not folded; `chat`: the column's kept width, 0
    /// while it is closed.
    public static BoardWindowLayout For(double total, bool sideOpen, double chat)
    {
        double column = chat > 0 ? Math.Clamp(chat, ChatMin, ChatMax) : 0;
        double least = column > 0 ? ChatMin : 0;
        if (!sideOpen) return new BoardWindowLayout(0, Shrunk(column, least, total - BoardMin), false);

        double side = Shrunk(SideWide, SideMin, total - column - BoardMin);
        column = Shrunk(column, least, total - side - BoardMin);
        if (column <= 0 || total - side - column >= BoardMin) return new BoardWindowLayout(side, column, false);
        return new BoardWindowLayout(0, Shrunk(Math.Clamp(chat, ChatMin, ChatMax), ChatMin, total - BoardMin), true);
    }

    private static double Shrunk(double width, double least, double room) => Math.Max(least, Math.Min(width, Math.Floor(room)));
}
