namespace Bloom.Ui;

/// Something that draws itself one way in the default style and another in 이슬 and is kept while the style changes
/// (a control in a window built once): Restyles.All calls Restyle on it when the style switches.
internal interface IStyled
{
    void Restyle();
}
