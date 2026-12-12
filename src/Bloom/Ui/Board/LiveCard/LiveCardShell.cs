using Bloom.Board.App;
using Bloom.Search;

namespace Bloom.Ui.Board;

/// The real ILiveCardShell: links go to the default browser, text to the clipboard. A link is checked once more here, so
/// nothing but http and https ever reaches the shell.
internal sealed class LiveCardShell : ILiveCardShell
{
    public void OpenLink(string url)
    {
        if (BoardUiUrls.Link(url) is { } link) Launch.Open(link);
    }

    public bool Copy(string text) => Launch.Copy(text);
}
