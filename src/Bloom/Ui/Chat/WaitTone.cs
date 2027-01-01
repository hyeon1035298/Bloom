using System;
using System.Windows;
using System.Windows.Controls;
using Bloom.Ai;
using Bloom.App;

namespace Bloom.Ui;

/// Who is asking in a conversation and when that turn started. The state is the one word in warning ink.
internal readonly record struct WaitTone(string Model, long At)
{
    public static string Reply => TaskTone.Reply;
    public static string Approval => TaskTone.Approval;

    public static SmoothBorder Around(UIElement content) => new()
    {
        Background = Theme.P.LeadPane,
        BorderBrush = Theme.P.CardLine,
        BorderThickness = new Thickness(1),
        Role = () => Radii.Block,
        Padding = new Thickness(16),
        Child = content,
    };

    public DockPanel Head(string title, string state, bool small = false)
    {
        var seat = ChatStrip.Tile(AiMark.Of(AiMark.KindOf(Model), 19), Theme.P.Selected);
        string? ago = At > 0 && At <= DateTimeOffset.MaxValue.ToUnixTimeMilliseconds() ? Engine.Ago(DateTimeOffset.FromUnixTimeMilliseconds(At).LocalDateTime) : null;
        var name = CardWords.Title(title, true, small ? 14 : 16, small ? 20 : 23);
        name.Margin = new Thickness(0, 0, 0, 2);
        return new ChatStrip(seat, name, CardWords.Words(state, TaskTone.WaitingInk, AiModels.Maker(Model), ago)) { MinHeight = ChatStrip.Seat };
    }

    /// 답변 대기 beside a conversation's name.
    public static SmoothBorder Badge(string words) => new()
    {
        Role = () => Radii.Control(18),
        Height = 18,
        Padding = new Thickness(8, 0, 8, 0),
        Background = Theme.P.Chip,
        VerticalAlignment = VerticalAlignment.Center,
        Child = Theme.Label(words, 11.5, TaskTone.WaitingInk, inBorder: true),
    };
}
