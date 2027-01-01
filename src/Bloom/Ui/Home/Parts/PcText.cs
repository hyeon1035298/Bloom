namespace Bloom.Ui;

/// How large a part of the PC writes its name and what there is to say of it.
internal readonly record struct PcText(double Name, double Words)
{
    /// In the system window.
    public static readonly PcText Window = new(TextSize.Row, TextSize.Aside);
}
