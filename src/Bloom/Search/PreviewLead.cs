using System.Windows.Media;

namespace Bloom.Search;

/// The large card of a result's preview (Ui\Preview\LeadCard.cs): words with a small line over and under them, or a
/// colour, or an icon. One of the three is set.
internal sealed class PreviewLead
{
    public string? Text;
    public string? Above; // over the words: the sum, what the value is
    public string? Below; // under the words
    public bool Answer; // a value and not words: large where it is a figure

    public Brush? Fill;

    public IconSpec? Icon;
}
