using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.App;
using Bloom.Clip;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// 클립보드: what was copied lately (search in it, and where there is room pick one kind); a click puts one back on the
/// clipboard.
internal sealed class ClipTool : ITool
{
    private readonly Host host;
    private readonly FrameworkElement view;
    private readonly StackPanel list = new() { Margin = new Thickness(6, 4, 6, 8) };
    private readonly TextBox search;
    private readonly TextBlock note;
    private readonly SmoothBorder newSnippet;
    private readonly Segmented kinds;
    private DateTime filled; // when the list's times were written

    /// From this width on the kinds are in one line; below it the list has them all.
    private const double KindsFrom = 440;

    public string Key => "clipboard";
    public string Name => Tr("클립보드", "Clipboard");
    public char Glyph => G.Paste;
    public FrameworkElement View => view;
    public FrameworkElement? Head => null;
    public string? State => null;

    public ClipTool(Host host)
    {
        this.host = host;
        var (field, box) = ToolUi.Field(Tr("클립보드 기록 찾기", "Search clipboard history"));
        search = box;
        var find = new DockPanel { Margin = new Thickness(12, 10, 12, 2) };
        var all = ToolUi.TextButton(Tr("모두 보기", "Show all"), ShowAll, quiet: true);
        all.Margin = new Thickness(ActionButton.Gap, 0, 0, 0);
        DockPanel.SetDock(all, Dock.Right);
        find.Children.Add(all);
        find.Children.Add(field);
        var tools = new DockPanel { Margin = new Thickness(16, 4, 12, 2) };
        newSnippet = ToolUi.TextButton(Tr("새 상용구", "New snippet"), NewSnippet, quiet: true);
        DockPanel.SetDock(newSnippet, Dock.Right);
        tools.Children.Add(newSnippet);
        note = Theme.T(Tr("누르면 다시 복사됩니다", "Click to copy again"), TextSize.Aside, Theme.P.TextFaint);
        note.VerticalAlignment = VerticalAlignment.Center;
        tools.Children.Add(note);
        kinds = new Segmented(new[]
        {
            (All, Tr("전체", "All")), ("text", Tr("텍스트", "Text")), ("link", Tr("링크", "Link")),
            ("color", Tr("색", "Color")), ("image", Tr("이미지", "Images")), ("files", Tr("파일", "Files")),
        }, All, form: SegmentedForm.Chips)
        { Margin = new Thickness(12, 6, 12, 0), HorizontalAlignment = HorizontalAlignment.Left, Visibility = Visibility.Collapsed };
        kinds.TakeKeyboard(arrows: true);
        kinds.Picked += _ => Fill();
        var controls = new StackPanel { Children = { find, kinds, tools } };
        view = ToolUi.WithList(controls, ToolUi.Scroll(list));
        view.SizeChanged += (_, e) => ShowKinds(e.NewSize.Width >= KindsFrom);
        search.TextChanged += (_, _) => Fill();
        // shown again (a docked tool hides with the launcher): "5분 전" counted from now
        ToolUi.AgoWhenShown(view, () => filled, Fill);
        host.Clipboard.Changed += OnChanged;
        UserCommands.Changed += ShowSnippetStep;
        ShowSnippetStep();
        Fill();
    }

    private const string All = "all";

    /// Without the choice in sight nothing says why part of the list is missing, so the whole list comes back.
    private void ShowKinds(bool on)
    {
        kinds.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (on || kinds.Value == All) return;
        kinds.Set(All);
        Fill();
    }

    private void ShowSnippetStep() => newSnippet.Visibility = Engine.SnippetCount == 0 ? Visibility.Visible : Visibility.Collapsed;

    private void ShowAll() => Open(Launcher.ClipHistoryTab, search.Text);

    private void NewSnippet()
    {
        Open(Launcher.ClipSnippetsTab, "");
        host.Window.StartForm(host.Engine.CommandForm("snippet", null, null));
    }

    private void Open(string tab, string text)
    {
        host.Window.PickClipTab(tab, allKinds: true);
        host.OpenView(Mode.Clipboard, text);
        if (!host.Window.IsActive) Native.Unattended.Activate(host.Window);
    }

    private void OnChanged() => view.Dispatcher.BeginInvoke(Fill);

    private void Fill()
    {
        filled = DateTime.Now;
        list.Children.Clear();
        if (!Settings.Current.ClipHistory)
        {
            list.Children.Add(EmptyState.Small(Tr("클립보드 기록 꺼짐", "Clipboard history is off")));
            var on = ToolUi.TextButton(Tr("켜기", "Turn On"), () =>
            {
                SettingEffects.ClipHistory(host, true);
                Fill();
            });
            on.HorizontalAlignment = HorizontalAlignment.Center;
            on.Margin = new Thickness(0, 10, 0, 0);
            list.Children.Add(on);
            return;
        }
        string q = search.Text.Trim();
        var items = (q.Length == 0 && kinds.Value == All ? host.Clipboard.Items.AsEnumerable() : host.Clipboard.Find(q, kinds.Value)).Take(40).ToList();
        if (items.Count == 0)
        {
            list.Children.Add(EmptyState.Small(q.Length == 0 && kinds.Value == All ? Tr("클립보드 기록 없음", "No clipboard history") : Tr("검색 결과 없음", "No results found")));
            return;
        }
        foreach (var e in items)
        {
            var main = ToolLine.Name(Text(e));
            var g = ToolLine.Make(Icons.OnTile(Icon(e), ToolLine.Seat), ToolLine.Words(main, e.Source), ToolLine.End(ToolUi.Ago(e.CopiedAt)));
            var entry = e;
            var row = ToolUi.Row(g, () =>
            {
                note.Text = host.Clipboard.Put(entry) ? Tr("복사 완료, 붙여넣기 가능", "Copied, ready to paste") : Tr("복사하지 못했습니다. 다시 시도하세요", "Copy failed. Try again");
                Announcements.Say(note, note.Text, "clipboard");
            }, main.Text);
            RowDragOut.Attach(row, () => new ResultItem { Data = entry }); // files and pictures; words stay
            list.Children.Add(row);
        }
    }

    /// The picture or the file itself, else what kind of words it is; a colour shows as the colour that was copied.
    private static IconSpec Icon(ClipEntry e)
    {
        if (e.Kind == "image") return IconSpec.Thumb(ClipboardHistory.ImagePath(e));
        if (e is { Kind: "files", Files: { Count: > 0 } files }) return IconSpec.Shell(files[0]);
        if (ClipboardHistory.Url(e) is not null) return IconSpec.Of(G.Link);
        if (ClipboardHistory.CopiedColor(e.Text ?? "") is not { } color) return IconSpec.Of(G.Document);
        var copied = new SolidColorBrush(color);
        copied.Freeze();
        return IconSpec.Swatch(copied);
    }

    /// One line for an entry: its text, the picture's size, or the files' names.
    private static string Text(ClipEntry e) => e.Kind switch
    {
        "image" => Tr($"그림 {e.Width}×{e.Height}", $"Image {e.Width}×{e.Height}"),
        "files" => Tr($"파일: {string.Join(", ", (e.Files ?? new()).Select(Path.GetFileName))}", $"Files: {string.Join(", ", (e.Files ?? new()).Select(Path.GetFileName))}"),
        _ => string.Join(" ", (e.Text ?? "").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0)),
    };

    public void FocusFirst() => search.Dispatcher.BeginInvoke(() =>
    {
        search.Focus();
        Keyboard.Focus(search);
    }, DispatcherPriority.Input);

    public void Closed()
    {
        host.Clipboard.Changed -= OnChanged;
        UserCommands.Changed -= ShowSnippetStep;
    }
}
