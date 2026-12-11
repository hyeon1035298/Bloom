using System;
using System.Threading.Tasks;
using System.Windows;
using Bloom.Board.Host;
using Bloom.Core;

namespace Bloom.App;

/// `Bloom.exe bloom://board/join?…` or `Bloom.exe --open <share link>` while a Bloom runs: this start hands the board
/// share link to the running Bloom over a pipe only this Windows user can open (LinePipe, its lines never logged: they
/// hold the share's key) and ends; the running Bloom opens the board (Host.OpenBoardLink). A start with no Bloom running
/// keeps the link and opens it itself (Options.BoardLink).
internal static class BoardLinkHandoff
{
    /// The running Bloom's pipe for share links handed over.
    public static string Pipe => Paths.Pipe("board-link");

    /// A start's argument that is a board share link: the Bloom link, or a web one (ShareLink.TryParse).
    public static bool IsLink(string? arg) => arg is { Length: > 0 and < LinePipe.MaxLine } && ShareLink.TryParse(arg, out _);

    /// The running Bloom, from its start: every link handed over that IsLink goes to `open` (true: opened).
    public static void Listen(string name, Func<string, Task<bool>> open) => LinePipe.Listen(name, IsLink, open, "board link", secret: true);

    /// The handing start: Done once the running Bloom opened the board (LinePipe.Send).
    public static LinePipe.Answer? Send(string name, string link, int answerMs = 15000) => LinePipe.Send(name, link, answerMs);

    /// A link that didn't open, said in a plain message box without the link (it holds the key): never silently.
    public static void Tell(string why)
    {
        Log.Write("board link: failed · " + why);
        MessageBox.Show(Tr("Bloom에서 공유 보드를 열지 못했습니다", "Bloom could not open the shared board") + "\n\n" + why, "Bloom", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    /// Why: the link is not a board share link, or 보드 is switched off in 설정 › 기능.
    public static string Refused => Tr("보드 공유 링크가 아니거나 보드 기능이 꺼져 있습니다", "Not a board share link, or Board is switched off");
}
