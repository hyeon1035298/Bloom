using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// The left column of 모두 보기: 새 작업, every job or one tool's with how many there are, the search between them, and
/// what is left of the AI account at the foot when Bloom knows it.
internal sealed class StudioHomeSide : DockPanel
{
    private const double RowHeight = PickerSpace.Row;

    private readonly ChoiceList list = new();
    private readonly TextBox find = StudioField.Bare("", TextSize.Row);
    private readonly ContentControl foot = new() { Focusable = false };
    private readonly StudioRow all;
    private readonly TextBlock allCount = StudioRow.Meta("");
    private readonly Dictionary<LabKind, (StudioRow Row, TextBlock Count)> tools = new();

    public StudioHomeSide(IStudioOwner owner)
    {
        SetDock(foot, Dock.Bottom);
        Children.Add(foot);
        Children.Add(StudioLook.Scroll(list));

        var fresh = StudioLook.Big(G.Add, Tr("새 작업", "New job"), () => owner.NewJob(), main: false);
        fresh.Margin = new Thickness(10, 12, 10, 12);
        fresh.ToolTip = Tr("새 작업 (Ctrl+N)", "New job (Ctrl+N)");
        list.Children.Add(fresh);

        all = new StudioRow(Theme.Glyph(StudioLook.GridGlyph, 14, Theme.P.TextDim), Tr("모든 작업", "All jobs"), allCount);
        all.Picked += () => Pick(null);
        list.Children.Add(all);
        list.Children.Add(FindRow());
        list.Children.Add(StudioLook.GroupRule());
        list.Children.Add(StudioLook.GroupHead(Tr("도구", "Tools")));
        foreach (var kind in Enum.GetValues<LabKind>())
        {
            var count = StudioRow.Meta("");
            var row = StudioTools.Row(kind, count);
            row.Picked += () => Pick(kind);
            tools[kind] = (row, count);
            list.Children.Add(row);
        }
        list.Children.Add(StudioLook.GroupRule());
        find.TextChanged += (_, _) => Changed?.Invoke();
    }

    /// Other jobs are asked for: another tool, other words.
    public event Action? Changed;

    /// The tool whose jobs are listed; null: every one's.
    public LabKind? Only { get; private set; }

    public string Words => find.Text;

    /// Every job again, with nothing searched.
    public void Reset()
    {
        Only = null;
        find.Text = "";
    }

    /// The counts, the chosen line and the account as they are now.
    public void Paint(IReadOnlyList<LabSession> jobs)
    {
        allCount.Text = Count(jobs.Count);
        all.On = Only is null;
        foreach (var (kind, (row, count)) in tools)
        {
            count.Text = Count(jobs.Count(s => s.Kind == kind));
            row.On = Only == kind;
        }
        var chosen = Only is { } only ? tools[only].Row : all;
        list.Choose(chosen, chosen); // the rows stay, so each stands for itself
        PaintUsage();
    }

    /// What is left of the account, at the foot.
    public void PaintUsage() => foot.Content = Usage();

    private void Pick(LabKind? kind)
    {
        if (Only == kind) return;
        Only = kind;
        Changed?.Invoke();
    }

    private static string Count(int n) => n == 0 ? "" : n.ToString(CultureInfo.InvariantCulture);

    public void FocusFind() => Dispatcher.BeginInvoke(() =>
    {
        find.Focus();
        find.SelectAll();
    }, System.Windows.Threading.DispatcherPriority.Loaded);

    /// Empties the search; false when it was empty.
    public bool ClearFind()
    {
        if (find.Text.Length == 0) return false;
        find.Text = "";
        return true;
    }

    /// 작업 찾기: a search field even before it is typed into.
    private SmoothBorder FindRow()
    {
        var words = new Grid { VerticalAlignment = VerticalAlignment.Center };
        var hint = Theme.T(Tr("작업 찾기", "Search jobs"), TextSize.Row, Theme.P.TextFaint, Theme.Regular, false);
        hint.IsHitTestVisible = false;
        words.Children.Add(hint);
        words.Children.Add(find);
        var mark = Theme.Glyph(G.Search, 14, Theme.P.TextDim);
        mark.Margin = new Thickness(0, 0, 10, 0);
        var row = new DockPanel();
        row.Children.Add(mark);
        row.Children.Add(words);
        var field = FieldPlate.Of(new SmoothBorder { Height = RowHeight, Margin = new Thickness(8, 8, 8, 0), Padding = new Thickness(10, 0, 10, 0), Child = row, Cursor = Cursors.IBeam, ToolTip = Tr("작업 찾기 (Ctrl+F)", "Search jobs (Ctrl+F)") }, find);
        AutomationProperties.SetName(find, hint.Text);
        find.FontWeight = Theme.Regular;
        find.Height = 20;
        TutorialParts.TabStop(find, Radii.Grown(Radii.Row, 2), new Thickness(34, 8, 10, 8));
        find.TextChanged += (_, _) => hint.Visibility = find.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        field.MouseLeftButtonDown += (_, e) =>
        {
            if (!find.IsKeyboardFocusWithin) find.Focus();
            e.Handled = true;
        };
        return field;
    }

    /// The account the lab's jobs ask from: its mark, what is left, when it starts again as the tip.
    private static FrameworkElement? Usage()
    {
        var ai = LabAiChoice.Default();
        if (ai.Provider is not ("claude" or "chatgpt") || ChatSides.Usage(AiAccounts.Chat(ai.Provider).Id) is not { } u) return null;
        var line = new DockPanel { Margin = new Thickness(18, 12, 18, 16) };
        if (UsageLogo.Of(ChatWindow.ProviderLogo(ai.Model), 14) is { } logo)
        {
            logo.VerticalAlignment = VerticalAlignment.Center;
            logo.Margin = new Thickness(0, 0, 9, 0);
            line.Children.Add(logo);
        }
        string left = Math.Round(u.Left).ToString(CultureInfo.InvariantCulture);
        line.Children.Add(Theme.T(Tr($"{left}% 남음", $"{left}% left"), 13, Theme.P.TextDim, Theme.Regular, false));
        if (u.Resets is { } at) line.ToolTip = ChatSides.ResetText(at);
        return line;
    }
}
