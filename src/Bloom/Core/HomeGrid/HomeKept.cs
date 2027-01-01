namespace Bloom.Core;

/// A plan as the history keeps it: what a page cannot hold of it, and nothing of the window and the contents it was drawn for.
internal sealed record HomeKept(HomePart? Root, double Room, int Wide)
{
    public HomeKept Renamed(string key, string name) => this with { Root = Root?.Map(b => b.Key == key ? b with { Key = name } : b) };

    public HomePlan For(HomeFit fit) => new HomePlan(Root, Room, Wide, fit).For(fit);
}
