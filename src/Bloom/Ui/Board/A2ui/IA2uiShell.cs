namespace Bloom.Ui.Board;

/// Where a live card's local actions leave Bloom: an http or https link opened in the default browser (openUrl, a Video's
/// or an AudioPlayer's 열기) and text put on the clipboard (copyText, a ColorSwatch). A seam so QA and tests record
/// them instead of opening a browser or touching the real clipboard.
internal interface IA2uiShell
{
    /// Opens `url`, already checked to be http or https (A2uiUrls.Link).
    void OpenLink(string url);

    /// Puts `text` on the clipboard; false when that failed.
    bool Copy(string text);
}
