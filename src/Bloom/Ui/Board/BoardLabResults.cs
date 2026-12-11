using System;
using System.Collections.Generic;
using System.Windows;
using Bloom.App;

namespace Bloom.Ui.Board;

/// 실험실 결과 가져오기, for the right-click menu and the tool pill's + 카드: the finished lab sessions as a PickerMenu list,
/// and the one picked placed as its framed bundle with its top-left at a board point, then selected.
internal static class BoardLabResults
{
    public const double ListWidth = 300;

    public static string Title => Tr("실험실 결과 가져오기", "Import lab results");

    /// The list's rows: each session's title, its kind and time under it; one faint line when none has finished.
    /// `at` gives the board point when a row is picked.
    public static List<PickerItem> Items(BoardUiState state, Func<Point> at)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(at);
        var items = new List<PickerItem> { PickerItem.Section(Title) };
        var sessions = state.Manager.Lab.Finished();
        if (sessions.Count == 0)
        {
            items.Add(new PickerItem(Tr("끝난 실험이 없습니다", "No finished experiments"), Dim: true));
            return items;
        }
        foreach (var s in sessions)
        {
            string id = s.Id;
            items.Add(new PickerItem(
                s.Title,
                Sub: LabKindText.Name(s.Kind) + " " + Engine.Ago(s.Created),
                Lead: () => Theme.Glyph(LabKindText.Glyph(s.Kind), 13, Theme.P.TextDim),
                Run: () => Place(state, id, at())));
        }
        return items;
    }

    private static void Place(BoardUiState state, string sessionId, Point world)
    {
        var placed = state.Manager.Lab.PlaceSession(state.BoardId, sessionId, world.X, world.Y);
        if (placed.Count == 0) return;
        state.RefreshSnapshot();
        state.SetSelection(placed);
    }
}
