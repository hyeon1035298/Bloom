using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

internal sealed partial class Engine
{
    /// Use the same registered command, indexed app or quick timer as the search. Never run a path from the settings.
    private Section BigButtonBlock(HomeWidget w)
    {
        var block = new Section(Home.Name(w.Key))
        {
            Head = HomeHead.None,
            Size = _ => HomeSpec.Between(1, 5, 2, 100, 2).UpTo(4),
        };
        bool on = false;
        ResultItem? item = null;
        if (w.ButtonId is { Length: > 0 } id && Features.Shows(id))
        {
            if (SystemItems.Find(id) is { Kind: "cmd" } command) item = FromSys(command);
            else if (Apps.Apps.FirstOrDefault(a => a.Id == id) is { } app) item = FromApp(app);
            else if (id.StartsWith("timer:quick", StringComparison.Ordinal) && Features.Shows("cmd:timer"))
            {
                for (int i = 0; i < QuickMinutes.Length; i++)
                {
                    if (id != "timer:quick" + i) continue;
                    var length = TimeSpan.FromMinutes(QuickMinutes[i]);
                    item = QuickItem(i, length);
                    string label = Tr($"{Timers.DurationText(length)} 타이머", $"{Timers.DurationText(length)} timer");
                    on = Timers.Waiting.Any(e => e.Kind == "timer" && e.Label == label);
                    item.Title = label;
                    item.Subtitle = item.PrimaryLabel;
                    break;
                }
            }
        }
        void Choose() => ChooseButton(block);
        item ??= new ResultItem
        {
            Id = "button:choose",
            Kind = ItemKind.Command,
            Title = Tr("고르기", "Choose"),
            Subtitle = block.Title,
            PrimaryLabel = Tr("고르기", "Choose"),
            Icon = IconSpec.Of(G.Add),
            StayOpen = true,
            Run = Choose,
        };
        var other = item.MoreActions;
        item.MoreActions = () => [new ActionItem { Title = Tr("고르기", "Choose"), Glyph = G.Pen, StayOpen = true, Run = Choose }, .. (other?.Invoke() ?? [])];
        block.Items.Add(item);
        block.WidgetKey = (item.Id, on).ToString();
        block.Lay = at => BigButton.Lay(item, at, on);
        return block;
    }

    private void ChooseButton(Section block)
    {
        ActionItem Pick(string id, string title, char glyph) => new()
        {
            Title = title,
            Glyph = glyph,
            StayOpen = true,
            Run = () => ChangeBlock(block, saved => saved.ButtonId = id),
        };
        string commands = Tr("명령", "Command"), apps = Tr("앱", "App"), timers = Tr("타이머", "Timer");
        ActionItem Group(string title, char glyph, Func<List<ActionItem>> choices) => new()
        {
            Title = title,
            Glyph = glyph,
            StayOpen = true,
            Run = () => host.Window.Choose(title, choices()),
        };
        List<ActionItem> groups =
        [
            Group(commands, G.Bolt, () => [.. HomeCommands.Offered().Select(c => Pick(c.Id, c.Title, c.Glyph))]),
            Group(apps, G.Search, () => [.. Apps.Apps.Where(a => !HiddenResults.Has(a.Id)).OrderBy(a => a.Name).Select(a => Pick(a.Id, a.Name, G.Search))]),
        ];
        if (Features.Shows("cmd:timer"))
            groups.Add(Group(timers, G.Stopwatch, () => [.. QuickMinutes.Select((minutes, index) => Pick("timer:quick" + index, Timers.DurationText(TimeSpan.FromMinutes(minutes)), G.Stopwatch))]));
        host.Window.Choose(Home.Name("button"), groups);
    }
}
