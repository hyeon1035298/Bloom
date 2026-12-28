using System.Windows;

namespace Bloom.Ui;

/// The words of a style that are more than plain text.
/// `Title`: the weight of a group's title over what it names; `TitleFull`: it is in the ink of the words, else in the quieter one
/// of its place (Theme.Title). `Figure`: the weight of the large figures (Figure).
internal sealed record StyleWords(FontWeight Title, bool TitleFull, FontWeight Figure);
