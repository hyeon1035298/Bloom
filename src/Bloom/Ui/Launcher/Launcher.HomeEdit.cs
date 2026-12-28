using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// 홈 편집 (Ctrl+E): the home put together on its own blocks. They stand as they do otherwise, joined, named and sized
/// alike, and everything that edits them lies over them: the layer (Launcher.HomeEditLayer.cs) with the chosen block's
/// tools (Launcher.HomeEditTools.cs), its edges (Launcher.HomeEditSize.cs) and the drag (Launcher.HomeDrag.cs). The blocks
/// to put in are in the drawer under them (Launcher.HomeDrawer.cs). Here is which block is chosen, and each change as one
/// step that 되돌리기 takes back (HomeHistory) and the home shows at once.
internal sealed partial class Launcher
{
    private const string UsageKey = "usage", CommandsKey = Home.CommandsKey;

    /// A block as the home shows it: the key it goes by, that of the first it is drawn for; all of those, in their order
    /// (several: those drawn as one, HomeJoin); folded to its header.
    private sealed record EditedBlock(string Key, IReadOnlyList<string> Keys, bool Folded);

    public bool HomeEditing { get; private set; }

    /// The home is on the screen as it is edited: no other view (✎'s form), nothing typed.
    private bool EditsHome => HomeEditing && Mode == Mode.Root && box.Text.Length == 0;

    private List<EditedBlock> editedBlocks = [];
    private HashSet<string> homeShown = []; // the keys of all of them: a move goes past these only

    /// The block chosen, or (`Part`) that one alone of those drawn as one with it.
    private (string Key, bool Part)? chosen;

    public void ToggleHomeEdit()
    {
        if (HomeEditing)
        {
            EndHomeEdit();
            Refresh(true, still: true);
            return;
        }
        ChooseNoRow();
        HomeEditing = true;
        HomeHistory.Begin();
        OpenPanel();
        if (Mode != Mode.Root || box.Text.Length > 0) Go(Mode.Root);
        else Refresh(true);
    }

    /// Blocks are chosen in 홈 편집, not what is in them.
    private void ChooseNoRow()
    {
        if (sel >= 0 && sel < rows.Count) rows[sel].Selected = false;
        strip?.Select(-1);
        (sel, inStrip) = (-1, false);
    }

    /// 홈 편집 ends, with nothing left to take back; the caller draws the home again.
    private void EndHomeEdit()
    {
        CloseBlockMenu();
        CancelHold(); // a block still held goes back: the places it was held over are of this home, not of the next
        CancelStretch();
        ForgetTrial(); // what is drawn next has its own sections
        plateKey = null;
        (HomeEditing, chosen) = (false, null);
        tidySheet = null;
        tidyPage = null;
        editedBlocks = [];
        HomeHistory.End();
        ClosePanel();
    }

    /// The blocks of the home as it is drawn. The chosen one stays chosen while it is on the home; one that has come
    /// under another drawn as one with it is chosen as a part of that.
    private void TakeBlocks(List<Section> shown)
    {
        if (!EditsHome) return;
        HomeHistory.Follow();
        var was = editedBlocks;
        editedBlocks = [];
        foreach (var s in shown)
            if (s.HomeKey is { } key && !editedBlocks.Exists(b => b.Key == key)) editedBlocks.Add(new EditedBlock(key, s.HomeParts ?? [key], s.Collapsed));
        KeepPlaces(was);
        homeShown = [.. editedBlocks.SelectMany(b => b.Keys)];
        if (chosen is { } c) chosen = BlockOf(c.Key) is { } block ? (c.Key, block.Keys.Count > 1 && (c.Part || c.Key != block.Key)) : null;
    }

    private EditedBlock? BlockOf(string key) => editedBlocks.Find(b => b.Keys.Contains(key));

    private EditedBlock? ChosenBlock => chosen is { } c ? BlockOf(c.Key) : null;

    /// What the chosen one is made of: a part's own key, else those of its block.
    private IReadOnlyList<string> ChosenKeys => ChosenPlate is { } group ? [.. group.SelectMany(KeysOf)] : chosen is not { } c ? [] : c.Part ? [c.Key] : KeysOf(c.Key);

    /// The keys of the block drawn for `key`.
    private IReadOnlyList<string> KeysOf(string key) => BlockOf(key)?.Keys ?? [key];

    /// What the blocks `keys` are called: those drawn as one have a name together.
    private static string NameOf(IReadOnlyList<string> keys) => keys.Count == 1 ? Home.Name(keys[0])
        : HomeJoin.Group(keys[0]) switch
        {
            Home.FavoritesKey => Tr("즐겨찾기와 자주 여는 앱", "Favorites and Most Opened Apps"),
            HomeJoin.FadersGroup or HomeJoin.KeysGroup => string.Join(", ", keys.Select(Home.Name)),
            TokenViews.Summary => Tr("토큰", "Tokens"),
            _ => string.Join(", ", keys.Select(Home.Name)),
        };

    // ── choosing ────────────────────────────────────────────────────────────────────────────────

    /// Block `key` chosen (`part`: it alone of those drawn as one), and said to a screen reader; null: none. `turn`: the
    /// panel shows what there is to choose for it.
    private void ChooseBlock(string? key, bool part = false, bool turn = true)
    {
        if (turn && key is not null) TurnPanel(PanelTab.Block);
        (string, bool)? to = key is null ? null : (key, part);
        if (chosen == to && plateKey is null) return;
        plateKey = null;
        chosen = to;
        FollowHome();
        PlaceEdit();
        if (key is not null) editLayer?.Outline.Say(NameOf(ChosenKeys));
    }

    /// Block `key` of a block without a title line pressed: those drawn as one are chosen together first, as there is no
    /// title to press for that, and pressed again the one of them alone.
    private void ChooseIcons(string key)
    {
        bool part = BlockOf(key) is { Keys.Count: > 1 } block && ChosenBlock == block;
        ChooseBlock(part ? key : BlockOf(key)?.Key ?? key, part);
    }

    // ── changes ─────────────────────────────────────────────────────────────────────────────────

    /// `change` made to the blocks `keys` as one step, and shown; what they are of stays chosen, or is from now on.
    private void Edit(IReadOnlyList<string> keys, Action change, Action? back = null)
    {
        HomeHistory.Step(keys[0], change, back);
        if (HomeEditing && !keys.All(ChosenKeys.Contains)) chosen = (keys[0], keys.Count < KeysOf(keys[0]).Count);
        Refresh(true);
    }

    private void ChangePage(HomeSheet sheet, string key, HomePage page, string? run = null)
    {
        if (page.Same(sheet.Active)) return;
        HomeHistory.Step(key, () => sheet.Keep(page), run: run);
        chosen = (key, false);
        Refresh(true);
        if (page[key] is { } p)
            editLayer?.Outline.Say($"{NameOf(ChosenKeys)}, {p.X + 1}, {p.W} × {p.H}");
    }

    private void FoldBlock(string key, bool folded) => FoldBlocks([key], folded);

    private void FoldBlocks(IReadOnlyList<string> keys, bool folded) => Edit(keys, () =>
    {
        foreach (string key in keys) Home.SetCollapsed(key, folded);
    });

    /// Take the blocks off the home. Undo restores them.
    private void TakeOff(IReadOnlyList<string> keys)
    {
        string name = NameOf(keys);
        HomeHistory.Step(keys[0], () =>
        {
            if (homeGrid.Sheet is { } sheet && BlockOf(keys[0]) is { } block && block.Keys.All(keys.Contains) && HomeLayers.Of(block.Key).Count <= 1)
            {
                var page = sheet.Active;
                var fit = sheet.Fit.Editing(page);
                if (HomeMoves.Without(page.Tree, k => keys.Contains(k) || k == HomeSizing.Free) is { } tree)
                    sheet.Keep(page.Fill(fit, tree));
                else HomeHistory.Free = null;
            }
            foreach (string key in keys) Home.Set(key, false);
        });
        Refresh(true);
        ShowToast(Tr($"‘{name}’을(를) 홈에서 뺐습니다. Ctrl+Z를 눌러 되돌리세요", $"‘{name}’ taken off Home. Press Ctrl+Z to undo"));
    }

    /// Remove the height chosen by hand and let the block share the room again.
    private void ResetSize(IReadOnlyList<string> keys)
    {
        if (homeGrid.Sheet is not { } sheet || BlockOf(keys[0]) is not { } block || sheet.Active[block.Key] is not { } placed) return;
        var page = sheet.Active;
        var fit = sheet.Fit.Editing(page);
        var spec = fit.Spec(block.Key, placed.W);
        var usual = placed with { H = spec.Usual, Own = false };
        var reset = page with { Places = [.. page.Places.Select(p => p.Key == placed.Key ? usual : p)] };
        ChangePage(sheet, block.Key, reset.Rest(fit));
    }

    /// 되돌리기: the last change taken back, and what it was about chosen and in sight.
    private void UndoHome() => RestoreStep(false);
    private void RedoHome() => RestoreStep(true);

    private void RestoreStep(bool redo)
    {
        int width = Settings.Current.Width, page = HomeBook.At;
        if (!(redo ? HomeHistory.Redo(out string? key) : HomeHistory.Undo(out key))) return;
        if (Settings.Current.Width != width) TakeWidth(width);
        if (page != HomeBook.At) PageChanged();
        if (key is not null) chosen = (key, chosen == (key, true));
        Refresh(true);
        BringChosen();
    }

    // ── QA and tests ────────────────────────────────────────────────────────────────────────────

    /// The blocks as 홈 편집 has them: the keys each is drawn for.
    public IReadOnlyList<IReadOnlyList<string>> BlocksForQa => [.. editedBlocks.Select(b => b.Keys)];

    public (string Key, bool Part)? ChosenForQa => chosen;

    /// Block `key` pressed (`part`: on its own part of those drawn as one), scrolled into sight as for the mouse; null: the
    /// empty room beside the blocks.
    public void ChooseForQa(string? key, bool part = false)
    {
        ChooseBlock(key, part);
        BringChosen();
    }

    public void UndoForQa() => UndoHome();
    public void RedoForQa() => RedoHome();
}
