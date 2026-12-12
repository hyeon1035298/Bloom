using System.Globalization;

namespace Bloom.Ui.Board;

/// What every live card view of one owner (a board window's canvas, the AI chat) draws with: the seam for links and the
/// clipboard, and the culture the format functions use. The owner keeps it while its views live.
internal sealed class LiveCardKit
{
    public LiveCardKit(ILiveCardShell? shell = null) => Shell = shell ?? new LiveCardShell();

    /// Links and the clipboard (QA puts a recorder here).
    public ILiveCardShell Shell { get; set; }

    /// Numbers and dates follow the user's own settings.
    public static CultureInfo Culture => CultureInfo.CurrentCulture;
}
