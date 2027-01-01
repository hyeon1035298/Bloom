namespace Bloom.Core;

/// An open tool window (메모 · 타이머 · 계산기 · 클립보드) as it was left: attached to the launcher (laid out along an
/// edge, or where it was put beside it), or floating where it was put, on top or not.
internal sealed class ToolPlace
{
    public string Key { get; set; } = "";
    // right | left | bottom: automatic. free: dip at 100%, measured from the edge Hang follows.
    // null: floating. X, Y, W and H are the live window's rectangle in virtual-screen pixels.
    public string? Edge { get; set; }
    // free only: right | bottom | none, the edge followed on resize. Older free offsets may lack the gap.
    public string? Hang { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public int W { get; set; }
    public int H { get; set; }
    public int? Grown { get; set; } // Whole dip added for an open panel, null in older records.
    public bool OnTop { get; set; } // floating: above other windows (a sticky note); off until switched on
    public string? Note { get; set; } // 메모: the note it shows
}
