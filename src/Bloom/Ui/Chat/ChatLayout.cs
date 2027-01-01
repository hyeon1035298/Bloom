using System;

namespace Bloom.Ui;

/// The AI chat window's columns for its width (dips at Bloom's scale 1, the window's own content): the side, the reading
/// line (the conversation and the composer under it), and the rail "이 대화의 질문" beside the reading line with its
/// gap. The page lies on a sheet beside the side, and keeps Edge and a line's width clear of the window at the top, the
/// right and the foot, whether the sheet reaches the window's edges or stands in from them (ChatWindow.DressPage). At the
/// window's own first size the line fills the page inside its insets; in a wider one it stays as wide and is centred, and
/// from MiddleFrom on the rail has room beside it.
internal readonly record struct ChatLayout(double Read, double Rail, double RailGap)
{
    /// The least window width of each step.
    public const double WideFrom = 2200, MiddleFrom = 1500;

    /// The rail's least room from the page's right edge.
    public const double RailEdge = 24;

    /// The reading line at its widest.
    public const double Line = 894;

    /// What the page keeps clear of the window's edges at the top, the right and the foot, and the line's width it keeps
    /// clear on every side besides: the line between the side and the sheet is as wide.
    public const double Edge = 8, EdgeLine = 1;

    /// The work panel shares the sheet. Leave a full reading column even at the first width with the panel.
    public const double Detail = 300;
    private const double TalkLeast = 600;

    public static bool DetailFits(double width) => PageOf(width) >= Detail + TalkLeast;

    /// The side: its part of the window, its least and its most.
    private const double SideShare = 0.258, SideLeast = 240, SideMost = 272;

    /// The page from its edges to the line, and in a page narrower than NarrowPage.
    private const double Inset = 32;
    private const double NarrowInset = 20;
    private const double NarrowPage = 640;

    public static ChatLayout Wide => new(Line, 248, 72);
    public static ChatLayout Middle => new(Line, 220, 48);
    public static ChatLayout Narrow => new(Line, 0, 0);

    public static ChatLayout For(double width) => width >= WideFrom ? Wide : width >= MiddleFrom ? Middle : Narrow;

    /// The side's width in a window this wide.
    public static double SideOf(double width) => Math.Clamp(Math.Round(width * SideShare), SideLeast, SideMost);

    /// The page's width in a window this wide, inside what it keeps clear at both sides.
    public static double PageOf(double width) => width - SideOf(width) - Edge - 2 * EdgeLine;

    /// What the line keeps clear at both sides of a page this wide.
    public static double InsetOf(double page) => page > 0 && page < NarrowPage ? NarrowInset : Inset;

    /// Where the rail starts in a page this wide (PageOf): the reading line is centred.
    public double RailLeft(double page) => page / 2 + Read / 2 + RailGap;

    /// The rail fits beside the reading line in a page this wide.
    public bool RailFits(double page) => Rail > 0 && RailLeft(page) + Rail + RailEdge <= page;
}
