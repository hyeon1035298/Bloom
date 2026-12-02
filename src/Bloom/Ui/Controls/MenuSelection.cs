namespace Bloom.Ui;

/// The highlighted row of a keyboard-driven list: ↑↓ wrap around the ends.
internal static class MenuSelection
{
    /// The row after a ↓ (`down`) or ↑ from `sel` among `count` rows; -1 (nothing chosen yet) goes to the first row on ↓
    /// and the last on ↑. An empty list keeps `sel` as it is.
    public static int Step(int sel, int count, bool down)
    {
        if (count <= 0) return sel;
        if (down) return (sel + 1) % count;
        return sel <= 0 ? count - 1 : sel - 1;
    }
}
