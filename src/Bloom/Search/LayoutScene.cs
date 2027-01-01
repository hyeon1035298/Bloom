namespace Bloom.Search;

/// What the layout view shows over its places: the monitors with the window to move, and that window's program. `App` and
/// `Icon` are null with no window to move; `Title`: the window's own title, null where it says no more than App.
internal sealed record LayoutScene(LayoutPlan Plan, string? App, string? Title, IconSpec? Icon);
