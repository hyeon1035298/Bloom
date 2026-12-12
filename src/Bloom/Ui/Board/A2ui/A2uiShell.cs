using Bloom.Board.A2ui;
using Bloom.Search;

namespace Bloom.Ui.Board;

/// The real IA2uiShell: links go to the default browser, text to the clipboard. A link is checked once more here, so
/// nothing but http and https ever reaches the shell.
internal sealed class A2uiShell : IA2uiShell
{
    public void OpenLink(string url)
    {
        if (A2uiUrls.Link(url) is { } link) Launch.Open(link);
    }

    public bool Copy(string text) => Launch.Copy(text);
}
