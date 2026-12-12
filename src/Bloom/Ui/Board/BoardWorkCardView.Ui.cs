using System;
using System.Windows;
using Bloom.Board.Core;

namespace Bloom.Ui.Board;

/// A live card's part of the work card: who made it (the board's AI or an agent connected through the board MCP) and
/// when it last changed. Its controls are on the card itself; the agent alone changes what it shows.
internal sealed partial class BoardWorkCardView
{
    private void BuildUi(BoardItem item)
    {
        var ui = item.Ui ?? new BoardUi();
        var rows = new System.Windows.Controls.StackPanel { Margin = new Thickness(0, 14, 0, 0) };
        string maker = ui.Agent == BoardUi.AgentExternal ? Tr("외부 에이전트", "External agent") : Tr("보드 AI", "Board AI");
        rows.Children.Add(KeyValue(Tr("만든 곳", "Made by"), maker));
        var changed = DateTimeOffset.FromUnixTimeMilliseconds(Math.Max(item.UpdatedAt, item.CreatedAt)).LocalDateTime;
        rows.Children.Add(KeyValue(Tr("바뀐 때", "Changed"), ToolUi.Ago(changed)));
        Add(rows);
    }
}
