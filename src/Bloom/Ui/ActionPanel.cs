using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// Ctrl+K (더보기): every action of the selected item, filterable, run with Enter or its own shortcut.
/// It opens on the selected row itself (under it, or over it near the bottom) with the filter on top, growing out of
/// the row; without a row (chat, questions) it sits at the footer's corner.
/// Its other form is a question: the words, a note and the answers side by side, one of them chosen.
internal sealed class ActionPanel : SmoothBorder
{
    private readonly Launcher owner;
    private readonly Grid menu = new();
    private readonly StackPanel listPanel = new();
    private readonly StackPanel search;
    private readonly TextBlock heading;
    private readonly TextBox filter;
    private List<ActionItem> all = new();
    private readonly List<(Row row, ActionItem act)> rows = new();
    private readonly StackPanel question = new() { Margin = new Thickness(QuestionPad), Visibility = Visibility.Collapsed };
    private readonly List<(SmoothBorder button, ActionItem act)> answers = new();
    private int sel;
    private readonly MenuOpening opening = new();
    private readonly MotionTrack cover = new();
    private readonly PressElsewhere elsewhere;
    private readonly ScrollViewer scroller;

    // the list's usual cap (eight lines in four parts), and the gaps to the body's edges (the footer corner sits a little higher)
    private const double ListMax = 344, Edge = 8, FooterGap = 10;

    // a question's words from the panel's edge, its note under them, and its answers under both
    private const double QuestionPad = 20, NoteGap = 6, AnswerGap = 20;

    public bool IsOpen => Visibility == Visibility.Visible && IsHitTestVisible;

    // Scoped to this launcher so a preview that finishes loading under a question also loses its Enter hint.
    internal static readonly object ResultHints = new();

    /// The open panel's title (what opened it); empty for a menu that lies on the thing it is of.
    public string Heading { get; private set; } = "";

    public ActionPanel(Launcher owner)
    {
        this.owner = owner;
        owner.Resources[ResultHints] = Visibility.Visible;
        Width = 340;
        BorderThickness = new Thickness(1);
        Role = () => Radii.Menu;
        Look = c =>
        {
            MenuCard.Paint(c);
            c.LiftSoft(GlassLook.Window(Theme.P.Dark).Menu); // the glass menu's shadow, as the popup menus' (MenuCard)
        };
        menu.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        menu.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        menu.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        search = MenuLine.Search(Tr("할 일 찾기…", "Search actions…"), out filter);
        menu.Children.Add(search);
        heading = MenuLine.Section("");
        Grid.SetRow(heading, 1);
        menu.Children.Add(heading);
        scroller = PickerSpace.Scroller(listPanel);
        scroller.MaxHeight = ListMax;
        scroller.Margin = new Thickness(0, 0, 0, MenuCard.Inset);
        Grid.SetRow(scroller, 2);
        menu.Children.Add(scroller);
        Child = new Grid { Children = { menu, question } };
        elsewhere = new PressElsewhere(Close); // the launcher sees the ones in it
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible && IsOpen) elsewhere.Start();
            else elsewhere.Stop();
        };
        filter.TextChanged += (_, _) => Build();
    }

    /// `title`: what the lines are of ("" where the panel lies on it). `select`: the row to start on (a menu opens on its
    /// current choice). `anchor`: the selected row's box in the launcher body (null: the footer's corner).
    public void Open(string title, List<ActionItem> actions, int select = 0, Rect? anchor = null)
    {
        Begin(title, asks: false);
        all = [.. actions.OrderBy(a => a.Part)]; // the order inside a part stays
        heading.Text = title;
        heading.Visibility = title.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (filter.Text.Length > 0) filter.Text = ""; // its TextChanged builds the list
        else Build();
        if (select > 0 && select < rows.Count)
        {
            sel = select;
            Paint();
        }
        Show(anchor);
        if (sel > 0) Dispatcher.BeginInvoke(Paint, System.Windows.Threading.DispatcherPriority.Loaded); // scroll to it once laid out
        filter.Focus();
        Keyboard.Focus(filter);
    }

    /// Asks before something is done, with the answer at `chosen` for Enter to take.
    public void Ask(string words, string? note, ActionItem[] choices, int chosen)
    {
        Begin(words, asks: true);
        ClearRows();
        var p = Theme.P;
        question.Children.Add(new TutorialParts.EvenLines(Theme.T(Hangul.KeepAll(words), TextSize.Title, p.Text, Theme.Semi), 24, 4));
        if (note is not null)
        {
            var more = Theme.T(Hangul.KeepAll(note), TextSize.Note, p.TextDim, ellipsis: false);
            TutorialParts.Lines(more, 20);
            more.TextWrapping = TextWrapping.Wrap;
            more.Margin = new Thickness(0, NoteGap, 0, 0);
            question.Children.Add(more);
        }
        var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, AnswerGap, 0, 0) };
        bool danger = choices.Any(a => a.Danger); // then no answer is in the accent: the ring alone says which one Enter takes
        for (int i = 0; i < choices.Length; i++)
        {
            var act = choices[i];
            var button = act.Danger ? ActionButton.RedWords(ActionButton.Make(act.Title, ButtonTone.Danger, () => owner.RunAction(act)))
                : ActionButton.Make(act.Title, primary: i == chosen && !danger, () => owner.RunAction(act));
            button.Focusable = true; // a screen reader reads the chosen one; its keys are the panel's (HandleKey)
            button.FocusVisualStyle = null;
            AutomationProperties.SetHelpText(button, note is null ? words : words + "\n" + note);
            answers.Add((button, act));
            line.Children.Add(button);
        }
        question.Children.Add(line);
        sel = chosen;
        Show(null);
        Paint();
    }

    /// The panel's one form or the other, in the style of now, over whatever it showed.
    private void Begin(string title, bool asks)
    {
        cover.Stop();
        if (asks || answers.Count > 0) owner.Resources[ResultHints] = asks ? Visibility.Hidden : Visibility.Visible;
        IsEnabled = IsHitTestVisible = true;
        Restyle(); // the style now: a switch made before the launcher was first shown never reached it (Restyles walks shown windows)
        Heading = title;
        question.Children.Clear();
        answers.Clear();
        question.Visibility = asks ? Visibility.Visible : Visibility.Collapsed;
        menu.Visibility = asks ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Show(Rect? anchor)
    {
        if (IsVisible) elsewhere.Start(); // replaced before the last card faded
        Visibility = Visibility.Visible;
        Place(anchor);
        opening.Open(this, RenderTransformOrigin);
    }

    private void Place(Rect? anchor)
    {
        HorizontalAlignment = HorizontalAlignment.Right;
        var body = Parent as FrameworkElement;
        double room = body?.ActualHeight ?? 0;
        double h = menu.Visibility == Visibility.Visible ? Fit(room) : 0;
        if (anchor is not { } a || body is null || room <= 0)
        {
            VerticalAlignment = VerticalAlignment.Bottom;
            Margin = new Thickness(0, 0, 12, FooterGap);
            RenderTransformOrigin = new Point(1, 1);
            return;
        }
        double top;
        if (a.Bottom + 4 + h <= room - Edge)
        {
            top = a.Bottom + 4; // under the row, growing down from it
            RenderTransformOrigin = new Point(1, 0);
        }
        else if (a.Top - 4 - h >= Edge)
        {
            top = a.Top - 4 - h; // over it, growing up
            RenderTransformOrigin = new Point(1, 1);
        }
        else
        {
            top = Math.Max(Edge, room - h - Edge);
            RenderTransformOrigin = new Point(1, a.Top < top + h / 2 ? 0 : 1);
        }
        VerticalAlignment = VerticalAlignment.Top;
        // its right edge meets the row's, but a row in a split view's left column ends near the middle: kept inside the
        // body's left edge there, where the panel was cut off (more so at a larger size, the body being fewer dips wide)
        double right = Math.Max(12, body.ActualWidth - a.Right + 10);
        Margin = new Thickness(0, top, Math.Max(0, Math.Min(right, body.ActualWidth - Width - Edge)), 0);
    }

    /// Measure the rows themselves: on reopening, the scroller can still report the height of the empty list
    /// between menus. That would put a long menu below a low row with room for only its first few actions.
    private double Fit(double room)
    {
        var size = new Size(Width - BorderThickness.Left - BorderThickness.Right, double.PositiveInfinity);
        search.Measure(size);
        heading.Measure(size);
        listPanel.Measure(size);
        double frame = BorderThickness.Top + search.DesiredSize.Height + heading.DesiredSize.Height
            + scroller.Margin.Bottom + BorderThickness.Bottom;
        scroller.MaxHeight = room > 0 ? Math.Clamp(room - Edge - FooterGap - frame, PickerSpace.Row, ListMax) : ListMax;
        return frame + Math.Min(scroller.MaxHeight, listPanel.DesiredSize.Height);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        opening.Finish();
        base.OnDpiChanged(oldDpi, newDpi);
    }

    public void Close()
    {
        if (!IsOpen) return;
        IsEnabled = IsHitTestVisible = false;
        if (answers.Count > 0) owner.Resources[ResultHints] = Visibility.Visible;
        elsewhere.Stop();
        all = [];
        // Leave the card at the size it reached. A new menu can replace the picture in this same turn.
        opening.Hold();
        double from = Opacity;
        cover.Play(this, Motion.ByPointer ? Motion.CoverMs : 0, t => Opacity = from * (1 - t), () =>
        {
            Visibility = Visibility.Collapsed;
            opening.Finish();
            heading.Text = Heading = "";
            question.Children.Clear();
            answers.Clear();
            ClearRows();
        }, fade: true);
        owner.ActionsClosed();
    }

    private void ClearRows()
    {
        listPanel.Children.Clear();
        rows.Clear();
    }

    private void Build()
    {
        ClearRows();
        var q = new Query(filter.Text);
        bool icons = all.Exists(a => a.Glyph != '\0');
        foreach (var a in all)
        {
            if (!q.IsEmpty && Matcher.Score(q, new MatchTarget(a.Title)) <= 0) continue;
            if (q.IsEmpty && rows.Count > 0 && rows[^1].act.Part != a.Part) listPanel.Children.Add(MenuLine.Rule());
            var r = MenuLine.Action(listPanel, a, icons, shortcuts: true);
            var act = a;
            r.Clicked = () => owner.RunAction(act);
            rows.Add((r, a));
            listPanel.Children.Add(r);
        }
        if (rows.Count == 0 && !q.IsEmpty)
        {
            // a faint line, so a filter that matches nothing doesn't read as an empty panel
            listPanel.Children.Add(MenuLine.Section(Tr("검색 결과 없음", "No results found")));
        }
        sel = 0;
        Paint();
    }

    private void Paint()
    {
        if (answers.Count > 0)
        {
            for (int i = 0; i < answers.Count; i++) ButtonLook.Ring(answers[i].button, i == sel);
            Keyboard.Focus(answers[sel].button);
            return;
        }
        for (int i = 0; i < rows.Count; i++)
            if (rows[i].row.Selected != (i == sel)) rows[i].row.Selected = i == sel;
        if (sel >= 0 && sel < rows.Count) rows[sel].row.BringIntoView();
    }

    public bool HandleKey(Key key, bool repeat = false)
    {
        // Holding the key that opened a question is not a second press to answer it.
        if (repeat && answers.Count > 0 && key is Key.Enter or Key.Space) return true;
        opening.Finish();
        if (answers.Count > 0) return AnswerKey(key);
        switch (key)
        {
            case Key.Escape or Key.Tab:
                Close();
                return true;
            case Key.Down:
                if (rows.Count > 0) sel = (sel + 1) % rows.Count;
                Paint();
                return true;
            case Key.Up:
                if (rows.Count > 0) sel = (sel - 1 + rows.Count) % rows.Count;
                Paint();
                return true;
            case Key.Enter:
                if (sel >= 0 && sel < rows.Count) owner.RunAction(rows[sel].act);
                return true;
            case Key.K when (Keyboard.Modifiers & ModifierKeys.Control) != 0:
                Close();
                return true;
        }
        return false;
    }

    /// A question's keys: the arrows stop at the last answer, Tab goes round, and nothing else gets past it to the search
    /// line behind.
    private bool AnswerKey(Key key)
    {
        switch (key)
        {
            case Key.Escape:
                Close();
                return true;
            case Key.Enter or Key.Space:
                owner.RunAction(answers[sel].act);
                return true;
            case Key.Tab:
                sel = (sel + 1) % answers.Count;
                Paint();
                return true;
            case Key.Right or Key.Down:
                sel = Math.Min(sel + 1, answers.Count - 1);
                Paint();
                return true;
            case Key.Left or Key.Up:
                sel = Math.Max(sel - 1, 0);
                Paint();
                return true;
        }
        return (Keyboard.Modifiers & ModifierKeys.Alt) == 0; // Alt+F4 and the like stay Windows'
    }
}
