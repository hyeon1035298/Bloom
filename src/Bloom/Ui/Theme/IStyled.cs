namespace Bloom.Ui;

/// Something that draws itself in the style shown and is kept while the style changes
/// (a control in a window built once): Restyles.All calls Restyle on it when the style switches.
internal interface IStyled
{
    void Restyle();
}
