namespace Bloom.Search;

/// The parts of a result's menu, in the order they stand in: opening and using it, changing it, what Bloom keeps of it
/// (favorites, shortcut, home, search), and what cannot be undone.
internal enum ActionGroup
{
    Run,
    Item,
    Bloom,
    Danger,
}
