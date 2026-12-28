using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.Addons;
using Bloom.Native;

namespace Bloom.Ui;

/// What 작업표시줄 꾸미기's card can put on the taskbar or its island and take off again, each one press: the parts as tiles
/// with a picture (TaskbarEditTile), a new folder after them, and the small icons as chips (TaskbarEditChips).
internal sealed class TaskbarEditShelf : StackPanel
{
    private const double Gap = 8;

    /// The least a tile is wide; in a narrower card they stand in more rows.
    private const double Least = 104;

    private readonly TaskbarEdit edit;
    private readonly Action turned;
    private readonly bool battery = SystemEffects.HasBattery();
    private readonly List<(TaskbarPiece piece, TaskbarPieceButton button)> pieces = new();
    private TaskbarEditChips? chips;
    private string? holds;
    private double room;

    /// `turned`: the chips take another height.
    public TaskbarEditShelf(TaskbarEdit edit, Action turned)
    {
        this.edit = edit;
        this.turned = turned;
        Follow();
    }

    /// What is on the taskbar now, and what can be: made anew only when that is something else (the island's, a folder).
    public void Follow()
    {
        var offered = TaskbarPiece.Offered(edit.View, edit.Schema, edit.Values, battery).ToList();
        bool folder = edit.View == TaskbarView.Bar && edit.Schema["folders.enabled"] is not null && edit.Values.Bool("folders.enabled");
        string now = $"{edit.View} {folder} {string.Join(' ', offered.Select(p => p.Key))}";
        if (now != holds)
        {
            holds = now;
            Build(offered, folder);
        }
        foreach (var (piece, button) in pieces)
        {
            button.On = piece.Shown(edit.Values);
            if (button is TaskbarEditTile tile) tile.Show(TaskbarPieceArt.Look(piece, edit.Values), () => TaskbarPieceArt.Of(piece, edit.Values));
        }
    }

    /// Lays it out in a card that has `wide` for it.
    public void Fit(double wide)
    {
        room = wide;
        chips?.Fit(wide);
    }

    public bool ListKey(Key key) => chips?.ListKey(key) == true;

    internal void ShowAllForQa() => chips?.Turn(true);

    private void Build(List<TaskbarPiece> offered, bool folder)
    {
        Children.Clear();
        pieces.Clear();
        chips = null;
        if (offered.Count == 0 && !folder) return;
        var help = Theme.T(Tr("누르면 넣고, 한 번 더 누르면 뺍니다", "Press to add, press again to remove"), Row.HomeRest, Theme.P.TextFaint);
        help.Margin = new Thickness(4, 12, 4, 8);
        Children.Add(help);

        var tiles = new List<TaskbarEditTile>();
        foreach (var piece in offered.Where(p => p.Tile))
        {
            var tile = new TaskbarEditTile(piece.Name(edit.Schema), () => edit.Turn(piece));
            tiles.Add(tile);
            pieces.Add((piece, tile));
        }
        if (folder)
        {
            var make = new TaskbarEditTile(Tr("새 폴더", "New folder"), () => edit.Pick(TaskbarEdit.NewFolder));
            make.Show("", TaskbarPieceArt.Folder);
            tiles.Add(make);
        }
        var grid = new EvenGrid(tiles.Count, Least) { Margin = new Thickness(-Gap / 2, -Gap / 2, -Gap / 2, 0) };
        foreach (var tile in tiles)
        {
            tile.Margin = new Thickness(Gap / 2);
            grid.Children.Add(tile);
        }
        Children.Add(grid);

        var small = new List<TaskbarEditChip>();
        foreach (var piece in offered.Where(p => !p.Tile))
        {
            var chip = new TaskbarEditChip(piece.Glyph, piece.Name(edit.Schema), () => edit.Turn(piece));
            small.Add(chip);
            pieces.Add((piece, chip));
        }
        if (small.Count == 0) return;
        chips = new TaskbarEditChips(small, turned);
        Children.Add(new Border { Child = chips, Margin = new Thickness(0, Gap / 2, 0, 0) });
        if (room > 0) chips.Fit(room);
    }
}
