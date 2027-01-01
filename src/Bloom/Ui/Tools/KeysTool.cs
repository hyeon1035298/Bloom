using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// 단축키: the shortcuts given to single items (Ctrl+K › 단축키 지정), each with the app, folder or command it opens and
/// its keys — to look up what was set. A click runs the item; 바꾸기 opens 설정 › 도구, where they change.
internal sealed class KeysTool : ITool
{
    private readonly Host host;
    private readonly Grid view = new();
    private readonly StackPanel list = new() { Margin = new Thickness(6, 4, 6, 8) };
    private readonly TextBox search;
    private string drawn = "\0"; // what the list shows now (the search, each item, its keys and their state): unchanged = not redrawn

    public string Key => "keys";
    public string Name => Tr("단축키", "Shortcuts");
    public char Glyph => G.Keyboard;
    public FrameworkElement View => view;
    public FrameworkElement? Head => null;
    public string? State => null;

    public KeysTool(Host host)
    {
        this.host = host;
        view.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        view.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        view.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        view.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var (field, box) = ToolUi.Field(Tr("앱 이름 또는 단축키로 찾기", "Search by app name or shortcut"));
        search = box;
        field.Margin = new Thickness(12, 10, 12, 2);
        view.Children.Add(field);
        var note = Theme.T(Tr("지정된 단축키, 클릭해서 실행", "Assigned shortcuts, click to run"), 11.5, Theme.P.TextFaint);
        note.Margin = new Thickness(16, 4, 16, 2);
        Grid.SetRow(note, 1);
        view.Children.Add(note);
        var scroll = ToolUi.Scroll(list);
        Grid.SetRow(scroll, 2);
        view.Children.Add(scroll);
        var change = ToolUi.TextButton(Tr("단축키 바꾸기와 지우기", "Change or remove shortcut"), () => host.OpenSettings("shortcuts"));
        change.Margin = new Thickness(12, 9, 12, 10);
        var foot = new StackPanel { Children = { RuledRows.Line(default), change } }; // it stays while the list scrolls
        Grid.SetRow(foot, 3);
        view.Children.Add(foot);
        search.TextChanged += (_, _) => Fill();
        // set or changed elsewhere (Ctrl+K, 설정): looked at again whenever the window comes up or the mouse comes in,
        // redrawn only when something changed
        view.IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is true) Fill();
        };
        view.MouseEnter += (_, _) => Fill();
        Fill();
    }

    private void Fill()
    {
        var all = ItemKeys.All.ToList();
        string q = search.Text.Trim();
        string now = q + "\n" + string.Join("\n", all.Select(k => $"{k.Item.Id}={k.Combo}:{host.Shortcuts?.Status("item:" + k.Item.Id)}"));
        if (now == drawn) return;
        drawn = now;
        list.Children.Clear();
        if (all.Count == 0)
        {
            list.Children.Add(EmptyState.Small(Tr("지정된 단축키 없음", "No shortcuts assigned"), Tr("런처에서 항목을 고르고 Ctrl+K로 지정하세요", "Select an item in the launcher and press Ctrl+K to assign one")));
            var pick = ToolUi.TextButton(Tr("런처에서 항목 선택", "Select item in launcher"), () => host.OpenView(Mode.Root));
            pick.HorizontalAlignment = HorizontalAlignment.Center;
            pick.Margin = new Thickness(0, 10, 0, 0);
            list.Children.Add(pick);
            return;
        }
        var shown = ItemKeys.Matching(q);
        if (shown.Count == 0)
        {
            list.Children.Add(EmptyState.Small(Tr("검색 결과 없음", "No results found")));
            return;
        }
        var rows = new RuledRows(10);
        foreach (var k in shown) rows.Children.Add(Row(k));
        list.Children.Add(rows);
    }

    /// The item's icon and name (what it is under it, or that another app holds the keys), its key caps on the right.
    private SmoothBorder Row(ItemKey k)
    {
        var item = host.Engine.FromFavorite(k.Item);
        var icon = item?.Icon is { } spec ? Icons.Build(spec, 22) : Theme.Glyph(G.Info, 13, Theme.P.TextFaint);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.VerticalAlignment = VerticalAlignment.Center;
        var text = new StackPanel { Children = { ToolLine.Name(k.Item.Title) } };
        string? sub = item is null ? Tr("항목을 찾지 못했습니다. 위치를 확인하거나 단축키를 다시 지정하세요.", "Item not found. Check its location or reassign the shortcut.")
            : host.Shortcuts?.Status("item:" + k.Item.Id) == "taken" ? Tr("다른 앱에서 사용 중인 키", "Key already in use by another app")
            : item.Accessory;
        if (sub is { Length: > 0 })
        {
            var s = ToolLine.Detail(sub);
            if (item is null || sub != item.Accessory) s.Foreground = Theme.P.Warn;
            text.Children.Add(s);
        }
        var caps = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (string part in Hotkeys.Parts(k.Combo)) caps.Children.Add(Keys.Cap(part));
        var g = ToolLine.Make(icon, text, caps);
        var entry = k.Item;
        return ToolUi.Row(g, () => host.RunItemKey(entry), $"{k.Item.Title}, {k.Combo}");
    }

    public void FocusFirst() => search.Dispatcher.BeginInvoke(() =>
    {
        search.Focus();
        Keyboard.Focus(search);
    }, DispatcherPriority.Input);

    public void Closed()
    {
    }
}
