namespace Bloom.Ui;

/// The AI chat window's columns for its width (dips at Bloom's scale 1, the window's own content): the list, the reading
/// line (the conversation and the composer under it), and the rail "이 대화의 질문" beside the reading line with its
/// gap. Three steps from the maximized frames: a 2560-class screen (WideFrom and up), a 1920-class one (MiddleFrom up
/// to WideFrom) and a 1280 × 720-class window under it, where the list and the line narrow and the rail goes.
internal readonly record struct ChatLayout(double Side, double Read, double Rail, double RailGap)
{
    /// The least window width of each step.
    public const double WideFrom = 2200, MiddleFrom = 1500;

    /// The rail's least room from the page's right edge.
    public const double RailEdge = 24;

    public static readonly ChatLayout Wide = new(320, 760, 248, 72);
    public static readonly ChatLayout Middle = new(296, 760, 220, 48);
    public static readonly ChatLayout Narrow = new(272, 640, 0, 0);

    public static ChatLayout For(double width) => width >= WideFrom ? Wide : width >= MiddleFrom ? Middle : Narrow;

    /// Where the rail starts in a page this wide (the window less the list and its rule): the reading line is centred.
    public double RailLeft(double page) => page / 2 + Read / 2 + RailGap;

    /// The rail fits beside the reading line in a page this wide.
    public bool RailFits(double page) => Rail > 0 && RailLeft(page) + Rail + RailEdge <= page;
}
