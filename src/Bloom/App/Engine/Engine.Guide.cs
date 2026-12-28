using System.Collections.Generic;
using System.Linq;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.App;

/// "?" alone in the root search: 쓸 수 있는 표현, the examples by kind (Core\Expressions). Enter puts the example into the
/// search line, so its answer shows right there and the launcher stays open.
internal sealed partial class Engine
{
    private List<Section> RootGuide()
    {
        var sections = new List<Section>();
        foreach (var kind in Expressions.On())
        {
            var s = new Section(kind.Title);
            s.Items.AddRange(Examples(kind));
            sections.Add(s);
        }
        return sections;
    }

    private IEnumerable<ResultItem> Examples(Expressions.Kind kind) => kind.Examples.Select((example, n) => new ResultItem
    {
        Id = $"guide:{kind.Id}:{n}",
        Kind = ItemKind.Command,
        Title = example.Input,
        Subtitle = example.Does,
        Icon = IconSpec.Of(kind.Glyph),
        PrimaryLabel = Tr("검색줄에 넣기", "Insert into search bar"),
        StayOpen = true,
        Run = () => host.Window.Go(Mode.Root, example.Input),
    });

    /// The kind of examples that says how one of Bloom's commands is reached by typing alone; null: it has none.
    private static string? ExamplesOf(string command) => command switch
    {
        "cmd:timer" or "cmd:calendar" => "timer",
        "cmd:layout" => "layout",
        "cmd:files" => "path",
        "cmd:quicklinks" => "quicklink",
        "cmd:emoji" => "emoji",
        "cmd:winget" => "install",
        "cmd:system" => "system",
        "cmd:notes" => "note",
        "cmd:ai" or "cmd:threads" => "ai",
        _ => null,
    };
}
