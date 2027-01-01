using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Bloom.Board.Core;
using Bloom.Board.Host;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.App;

/// 보드 in the search line and on the home: "보드" (or "board", also after "bloom" as the feature is named Bloom Board)
/// lists 새 보드 만들기 and the latest boards, "보드 무드" makes a board of that title at Enter and lists the boards whose
/// titles match; a pasted share link offers 공유 보드 참가. The boards are read only when the line asks for them
/// (Host.Boards is made then), never on other searches.
internal sealed partial class Engine
{
    /// The latest boards "보드" alone lists.
    private const int BoardRows = 5;

    [GeneratedRegex(@"^\s*(?:bloom\s*)?(?:보드|board)(?:\s+(\S.*))?$", RegexOptions.IgnoreCase)]
    private static partial Regex BoardLine();

    /// A pasted board share link: 공유 보드 참가 alone (the line holds the share's key, so no web search or other row is
    /// offered for it); null for anything else.
    internal Section? RootBoardLink(string text)
    {
        string line = text.Trim();
        if (!ShareLink.TryParse(line, out var link)) return null;
        var s = new Section(Tr("보드", "Board"));
        s.Items.Add(new ResultItem
        {
            Id = "board:join",
            Kind = ItemKind.Command,
            Title = Tr("공유 보드 참가", "Join shared board"),
            Subtitle = Tr($"{Browser.Web.HostOf(link.Origin) ?? link.Origin}, 브라우저의 보드 뷰어에서 열립니다", $"{Browser.Web.HostOf(link.Origin) ?? link.Origin}, opens in the browser's board viewer"), // never the key or the token
            Icon = IconSpec.Of(G.Board),
            PrimaryLabel = Tr("참가", "Join"),
            Run = () => host.OpenBoardShareUrl(line),
        });
        return s;
    }

    /// "보드" or "보드 <제목>": 새 보드 만들기 first (titled when a title follows), then the boards whose titles match (all of
    /// them, the latest first, for "보드" alone); null for any other line.
    internal Section? RootBoards(string text)
    {
        if (BoardLine().Match(text) is not { Success: true } m) return null;
        string title = m.Groups[1].Value.Trim();
        var s = new Section(Tr("보드", "Board"));
        s.Items.Add(NewBoardItem(title));
        IEnumerable<BoardIndexEntry> listed = host.Boards.List();
        if (title.Length > 0)
        {
            var q = new Query(title);
            listed = listed.Select(b => (b, sc: Matcher.Score(q, new MatchTarget(b.Title)))).Where(x => x.sc > 0).OrderByDescending(x => x.sc).Select(x => x.b);
        }
        foreach (var b in listed.Take(BoardRows)) s.Items.Add(BoardRow(b));
        return s;
    }

    /// The latest boards, or a way to start the first one.
    private Section BoardsBlock(HomeWidget w)
    {
        var all = host.Boards.List();
        var s = new Section(Home.Name(w.Key));
        foreach (var b in all.Take(Ui.DayList.Limit))
        {
            var row = BoardRow(b);
            row.Tip = row.Subtitle;
            row.Subtitle = null;
            row.Accessory = Ago(DateTimeOffset.FromUnixTimeMilliseconds(b.UpdatedAt).LocalDateTime);
            s.Items.Add(row);
        }
        if (s.Items.Count == 0) s.Items.Add(NewBoardItem(""));
        return s;
    }

    /// A board as a row: its title over "카드 12개 · 5분 전"; Enter or a click opens its window.
    private ResultItem BoardRow(BoardIndexEntry b)
    {
        string id = b.Id;
        string when = Ui.ToolUi.Ago(DateTimeOffset.FromUnixTimeMilliseconds(b.UpdatedAt).LocalDateTime);
        return new ResultItem
        {
            Id = "board:" + id,
            Kind = ItemKind.Command,
            Title = b.Title.Length > 0 ? b.Title : Tr("제목 없는 보드", "Untitled board"),
            Subtitle = Tr($"카드 {b.ItemCount}개, {when}", $"{b.ItemCount} cards, {when}"),
            Icon = IconSpec.Of(G.Board),
            PrimaryLabel = Tr("열기", "Open"),
            Run = () => host.OpenBoard(id),
        };
    }

    /// 새 보드 만들기, titled `title` when one is given.
    private ResultItem NewBoardItem(string title) => new()
    {
        Id = "board:new",
        Kind = ItemKind.Command,
        Title = title.Length > 0 ? Tr($"새 보드 ‘{title}’ 만들기", $"Create new board: {title}") : Tr("새 보드 만들기", "Create new board"),
        Subtitle = Tr("Enter로 만들고 보드 창에서 열기", "Press Enter to create and open in a board window"),
        Icon = IconSpec.Of(G.Add),
        PrimaryLabel = Tr("만들기", "Create"),
        Run = () => host.CreateAndOpenBoard(title.Length > 0 ? title : null),
    };
}
