using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

internal sealed partial class Engine
{
    /// A way into the launcher's chat, never another text field. A pinned side belongs only to this block.
    private Section AskBlock(HomeWidget w)
    {
        string model = host.Window.HomeAssistant(w.Assistant);
        string maker = AiModels.Maker(model);
        var block = new Section(Home.Name(w.Key))
        {
            Size = _ => HomeSpec.Between(2, 7, 2, HomeSpec.RowsWide, 2),
            WidgetKey = model,
        };
        block.Choice = () => Section2.Choice(maker, Tr("모델", "Model"), maker, near => ChooseAssistant(block, near));
        block.Items.Add(new ResultItem
        {
            Id = "ask:home",
            Kind = ItemKind.Ai,
            Icon = IconSpec.AiOf(AiMark.KindOf(model)),
            Title = Tr("무엇이든 물어보세요", "Ask anything"),
            StayOpen = true,
            Run = () => host.Window.AskFromHome(w.Assistant),
        });
        var recent = sampling && host.Chats.Threads.Count == 0 ? HomeSamples.Chats : host.Chats.Threads.Take(5);
        foreach (var chat in recent) block.Items.Add(FromChat(chat));
        block.Lay = at => AskPlane.Lay(block, at);
        return block;
    }

    private void ChooseAssistant(Section block, FrameworkElement near)
    {
        if (T3Session.On)
        {
            host.Window.AskFromHome(null, pick: true);
            return;
        }
        ActionItem Choice(string? side, string words) => new()
        {
            Title = words,
            Glyph = G.Chat,
            StayOpen = true,
            Run = () => ChangeBlock(block, saved => saved.Assistant = side),
        };
        List<ActionItem> choices = [Choice(null, Tr("기본", "Default"))];
        foreach (var side in AiModels.All().Select(AiModels.Provider).Distinct(StringComparer.Ordinal))
            choices.Add(Choice(side, AiModels.Maker(AiModels.DefaultModel(side))));
        host.Window.Choose(Tr("모델", "Model"), choices, near);
    }
}
