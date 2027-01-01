using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The window layout: the window to move at the place chosen, on a picture of the monitors (LayoutStage), over the
/// places as small pictures in groups side by side. The places are rows like any other, in the keyboard's order; the
/// arrow keys go among them as they stand.
internal sealed partial class Launcher
{
    /// The picture's height: what the places and their headers leave of the body, up to the size it is drawn for; on a
    /// low launcher no less than its words need, and the places under it scroll.
    private const double PlacesHigh = 309, StageLeast = 190, StageMost = 382;

    /// Under the picture, before the places' own headers.
    private const double StageBelow = 12;

    private readonly StackPanel placeArea = new() { Visibility = Visibility.Collapsed };
    private readonly ContentControl placeHead = new() { Focusable = false };
    private readonly LayoutStage layoutStage = new();
    private PlaceGroups? places; // the groups of the list shown now

    /// The picture over the list, shown for the view (or put away for another).
    private void SetPlaces(bool on)
    {
        placeArea.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        places = null;
        if (!on) layoutStage.Clear();
        if (!on) return;
        if (placeArea.Children.Count == 0)
        {
            placeArea.Margin = new Thickness(0, LauncherSpace.ListTop, 0, StageBelow);
            placeArea.Children.Add(placeHead);
            placeArea.Children.Add(layoutStage);
            listArea.SizeChanged += (_, _) =>
            {
                if (Mode == Mode.Layout && FitStage()) ShowPlace(Selected); // its words are sized for its height
            };
        }
        FitStage();
    }

    /// The picture given its height for the body's; true when that changed it.
    private bool FitStage()
    {
        double room = listArea.ActualHeight > 0 ? listArea.ActualHeight : Height - LauncherSpace.Bands;
        double high = Math.Round(Math.Clamp(room - PlacesHigh, StageLeast, StageMost));
        if (layoutStage.Height == high) return false;
        layoutStage.Height = high;
        return true;
    }

    /// A group of places in the list; returns the panel its rows go into.
    private Panel StartPlaces(Section s)
    {
        if (places is not { Parent: not null })
        {
            places = new PlaceGroups(Engine.LayoutGroupCount);
            list.Children.Add(places);
        }
        return places.AddGroup(s.Title ?? "", s.Items.Count);
    }

    /// The picture for the place chosen (`item`), or for the window alone where nothing matches what is typed.
    private void ShowPlace(ResultItem? item)
    {
        if (Engine.LayoutScene is not { } scene) return;
        bool any = scene.App is not null;
        placeHead.Content = Section2.Header(any ? Tr("옮길 창", "Window to move") : Tr("옮길 창이 없습니다", "No window to move"), null);
        if (item is null || WindowLayout.Find(item.Id) is not { } place)
        {
            layoutStage.Show(scene, null, null);
            return;
        }
        string? keys = ItemKeys.For(item.Id);
        layoutStage.Show(scene, place, keys,
            any ? ActionButton.Primary(item.PrimaryLabel, Keys.Enter, () => RunSelected(null)) : null,
            Engine.ItemKeyActions(item) is [var assign, ..] ? ActionButton.OnPlane(keys is null ? Tr("단축키 지정", "Assign shortcut") : Tr("단축키 바꾸기", "Change shortcut"), () => RunAction(assign)) : null,
            any && Engine.LayoutRestore() is var back && back.Title != place.Name ? ActionButton.OnPlane(back.Title, () => RunAction(back)) : null);
    }

    /// The arrow keys among the places. ← → stay the search line's while its caret is in the words.
    private bool PlaceKey(Key key)
    {
        if (Mode != Mode.Layout || places?.Parent is null || rows.Count == 0) return false;
        if (key is Key.Left or Key.Right && (box.SelectionLength > 0 || box.CaretIndex < box.Text.Length)) return false;
        var (dx, dy) = key switch { Key.Left => (-1, 0), Key.Right => (1, 0), Key.Up => (0, -1), Key.Down => (0, 1), _ => (0, 0) };
        if (dx == 0 && dy == 0) return false;
        if (rows[^1].ActualHeight <= 0) UpdateLayout(); // just drawn: the tiles have no place yet
        List<Rect> boxes = rows.ConvertAll(r => new Rect(r.TranslatePoint(default, list), r.RenderSize));
        Select(PlaceWalk.Step(boxes, sel, dx, dy));
        return true;
    }
}
