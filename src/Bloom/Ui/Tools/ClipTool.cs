using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Bloom.App;
using Bloom.Clip;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// 클립보드: what was copied lately (search in it); a click puts one back on the clipboard.
internal sealed class ClipTool : ITool
{
    private readonly Host host;
    private readonly FrameworkElement view;
    private readonly StackPanel list = new() { Margin = new Thickness(8, 4, 8, 8) };
    private readonly TextBox search;
    private readonly TextBlock note;
    private readonly SmoothBorder newSnippet;
    private DateTime filled; // when the list's times were written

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
        note = Theme.T(Tr("누르면 다시 복사됩니다", "Click to copy again"), 12.5, Theme.P.TextFaint);
        note.VerticalAlignment = VerticalAlignment.Center;
        tools.Children.Add(note);
        var controls = new StackPanel { Children = { find, tools } };
        view = ToolUi.WithList(controls, ToolUi.Scroll(list));
        search.TextChanged += (_, _) => Fill();
        // shown again (a docked tool hides with the launcher): "5분 전" counted from now
        ToolUi.AgoWhenShown(view, () => filled, Fill);
        host.Clipboard.Changed += OnChanged;
        UserCommands.Changed += ShowSnippetStep;
        ShowSnippetStep();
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
            list.Children.Add(ToolUi.Empty(Tr("클립보드 기록 꺼짐", "Clipboard history is off")));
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
        var items = (q.Length == 0 ? host.Clipboard.Items.AsEnumerable() : host.Clipboard.Find(q)).Take(40).ToList();
        if (items.Count == 0)
        {
            list.Children.Add(ToolUi.Empty(q.Length == 0 ? Tr("클립보드 기록 없음", "No clipboard history") : Tr("검색 결과 없음", "No results found")));
            return;
        }
        foreach (var e in items)
        {
            var g = new StackPanel();
            var main = ToolWords.Name(Text(e));
            g.Children.Add(main);
            g.Children.Add(ToolWords.Detail(ToolUi.Ago(e.CopiedAt) + (e.Source is { Length: > 0 } s ? ", " + s : "")));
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
