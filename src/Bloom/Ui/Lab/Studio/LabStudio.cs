using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Core;
using Bloom.Lab;

namespace Bloom.Ui;

/// 디자인 실험실's page over the whole of the AI chat window: the top line; the rail of jobs at the far left; the column of
/// what can be chosen; the job's screen (its canvas) with the ask line floating at its foot; the column of what is
/// chosen. 모두 보기 (StudioHome) takes the place of everything under the top line. The window (IStudioOwner) keeps the
/// jobs, their runs and what is sent; the page only shows them.
internal sealed class LabStudio : Grid, IStyled
{
    private const double AskGap = 14, AnswerGap = 9;

    private readonly IStudioOwner owner;
    private readonly StudioThumbs thumbs = new();
    private readonly StudioTop top;
    private readonly StudioRail rail;
    private readonly StudioTools tools;
    private readonly StudioAskBar ask;
    private readonly StudioAnswer answer;
    private readonly StudioHome home;
    private readonly LabChatPanel history = new() { Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Left, Width = LabChatPanel.ColumnWidth };
    private readonly SmoothBorder historyBox;

    /// Keeps the end of 작업 기록 clear of the ask line where that lies over it.
    private readonly Border historyRoom = new();
    private readonly Grid job = new(), middle = new() { ClipToBounds = true };
    private readonly ContentControl left = new() { Focusable = false }, right = new() { Focusable = false };
    private readonly ColumnDefinition railColumn = new() { Width = new GridLength(StudioLook.Rail) }, leftColumn = new() { Width = new GridLength(StudioLook.Left) }, rightColumn = new() { Width = new GridLength(StudioLook.Right) };
    private readonly RowDefinition underTop = new() { Height = GridLength.Auto };
    private readonly StudioSide choices, rightEdge;
    private readonly StackPanel floating = new() { VerticalAlignment = VerticalAlignment.Bottom };
    private LabView? view;
    private bool atHome;

    public LabStudio(IStudioOwner owner)
    {
        this.owner = owner;
        top = new StudioTop(owner);
        rail = new StudioRail(owner, thumbs);
        tools = new StudioTools(owner);
        ask = new StudioAskBar(owner);
        answer = new StudioAnswer(ToggleHistory);
        home = new StudioHome(owner, thumbs) { Visibility = Visibility.Collapsed };

        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(underTop);
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Children.Add(top);
        var under = StudioRule.Across();
        SetRow(under, 1);
        Children.Add(under);
        SetRow(job, 2);
        Children.Add(job);
        SetRow(home, 2);
        Children.Add(home);

        job.ColumnDefinitions.Add(railColumn);
        job.ColumnDefinitions.Add(leftColumn);
        job.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        job.ColumnDefinitions.Add(rightColumn);
        job.Children.Add(new StudioSide(rail));
        choices = new StudioSide(left);
        SetColumn(choices, 1);
        job.Children.Add(choices);
        SetColumn(middle, 2);
        job.Children.Add(middle);
        rightEdge = new StudioSide(right, right: true);
        SetColumn(rightEdge, 3);
        job.Children.Add(rightEdge);

        answer.Margin = new Thickness(0, 0, 0, AnswerGap);
        floating.Children.Add(answer);
        floating.Children.Add(ask);
        historyBox = new SmoothBorder
        {
            Child = history,
            Role = () => StyleForm.Now.Bands.Card ? Radii.Card : default,
            Look = b => b.Background = StyleForm.Now.Bands.Card ? Theme.P.Card : Theme.P.Solid,
            HorizontalAlignment = HorizontalAlignment.Left,
            Visibility = Visibility.Collapsed,
        };
        OutsidePress.Closes(historyBox, CloseHistory, OutsideClick.GoesOn, floating); // it is read while the next request is written
        SizeChanged += (_, _) => FitColumns();
        history.Foot = historyRoom;
        middle.SizeChanged += (_, _) =>
        {
            ClipStage();
            FitFloating();
        };
        floating.SizeChanged += (_, _) => FitFloating();
        Restyle();
    }

    /// The window's own buttons, in the top line while the lab shows.
    public StudioTop Bar => top;

    /// 모두 보기 is on screen.
    public bool AtHome => atHome;

    /// The job's 작업 기록 lies over the canvas.
    public bool HistoryOpen => historyBox.Visibility == Visibility.Visible;

    public void Restyle()
    {
        job.Margin = home.Margin = StudioSide.Edges;
        underTop.Height = new GridLength(StyleForm.Now.Bands.Lines ? PartLine.Thick : 0);
        FitColumns();
        ClipStage();
        FitFloating();
        if (atHome) home.Paint();
    }

    /// Only a resize or a change of style remakes the clip, not a pan of the canvas.
    private void ClipStage() => middle.Clip = StyleForm.Now.Bands.Card && middle.ActualWidth > 0 && middle.ActualHeight > 0
        ? SmoothBorder.Shape(new Rect(middle.RenderSize), Radii.Card) : null;

    private void FitColumns()
    {
        bool narrow = ActualWidth > 0 && ActualWidth < StudioLook.NarrowWindow;
        double gap = StudioSide.Room;
        railColumn.Width = new GridLength(StudioLook.Rail + gap);
        leftColumn.Width = new GridLength((narrow ? StudioLook.LeftNarrow : StudioLook.Left) + gap);
        bool alone = view?.Properties is null;
        rightColumn.Width = alone ? new GridLength(0) : new GridLength((narrow ? StudioLook.RightNarrow : StudioLook.Right) + gap);
    }

    /// The ask line and its answer over the canvas, clear of the rulers.
    private void FitFloating()
    {
        double rulers = view?.Stage is null ? 0 : StudioRuler.Thick;
        floating.Margin = new Thickness(AskGap + rulers, 0, AskGap, AskGap);
        historyBox.Margin = new Thickness(rulers, rulers, 0, 0);
        double askLeft = (rulers + middle.ActualWidth - ask.ActualWidth) / 2;
        bool over = floating.Visibility == Visibility.Visible && askLeft < rulers + LabChatPanel.ColumnWidth;
        historyRoom.Height = over ? floating.ActualHeight + 2 * AskGap : 0;
    }

    /// Shows a job's screen.
    public void Show(LabView next)
    {
        if (!ReferenceEquals(view, next))
        {
            Unhook();
            view = next;
            view.Changed += Parts;
            if (view.Stage is { } stage) stage.Canvas.ColourPicked += TakeColour;
            CloseHistory();
        }
        atHome = false;
        home.Leave();
        home.Visibility = Visibility.Collapsed;
        job.Visibility = Visibility.Visible;
        middle.Children.Clear();
        if (next.Parent is Panel was) was.Children.Remove(next);
        next.Stage?.Canvas.Wake();
        middle.Children.Add(next);
        middle.Children.Add(historyBox);
        middle.Children.Add(floating);
        Parts();
        PaintRail();
        rail.Reveal(next.Session.Id);
    }

    private void Unhook()
    {
        if (view is null) return;
        view.Changed -= Parts;
        if (view.Stage is { } stage) stage.Canvas.ColourPicked -= TakeColour;
        ask.Leave();
        answer.Show(null, false);
    }

    /// The eyedropper's colour goes to what is chosen, else on the clipboard; the pointer selects again.
    private void TakeColour(string hex)
    {
        if (view is not { Stage: { } stage } v) return;
        stage.Canvas.Tool = StudioTool.Select;
        if (!v.TakeColour(hex) && LabClipboard.Text(owner, hex)) owner.Toast(Tr($"{hex} 복사 완료", $"{hex} copied"));
        ask.Show(v);
    }

    /// The screen is taken away (another comes, or the window goes).
    public void Leave()
    {
        if (view is null) return;
        Unhook();
        view.Stage?.Canvas.Rest(); // while it can still be drawn: a screen kept for its run would hold its pictures
        view = null;
        CloseHistory();
        middle.Children.Clear();
        right.Content = null;
        tools.Release();
        if (!ReferenceEquals(left.Content, tools)) left.Content = null; // the tools are the page's: in sight all along, their choice goes to the next job's
        top.Show(null, "", [], null);
    }

    /// 모두 보기: every job as a picture, and the four tools to drop on.
    public void ShowHome(bool find)
    {
        atHome = true;
        view?.Stage?.Canvas.Rest();
        job.Visibility = Visibility.Collapsed;
        home.Visibility = Visibility.Visible;
        home.Enter(find);
        Restyles.Back(home);
        top.Show(null, Tr("디자인 실험실", "Design Lab"), [], null);
    }

    /// The jobs changed: the rail and 모두 보기 follow.
    public void PaintRail()
    {
        rail.Paint(view is { } v && !LabStore.Untouched(v.Session) ? v.Session : null);
        if (atHome) home.Paint();
    }

    /// The parts round the screen as it is now: the columns, the top line, the ask line.
    public void Parts()
    {
        if (view is not { } v || atHome) return;
        FitColumns();
        FitFloating();
        var list = v.Choices;
        if (v.Started) tools.Release();
        FrameworkElement? column = v.Started ? list : tools.With(v.Session.Kind, list);
        if (!ReferenceEquals(left.Content, column)) left.Content = column;
        if (!ReferenceEquals(right.Content, v.Properties)) right.Content = v.Properties;
        rightEdge.Visibility = v.Properties is null ? Visibility.Collapsed : Visibility.Visible;
        PaintBar();
        Restyles.Back(job, v, column, list, v.Properties); // a job left running and its columns are kept off the page
    }

    /// The top line and the ask line.
    public void PaintBar()
    {
        if (view is not { } v || atHome) return;
        bool nothing = LabStore.Untouched(v.Session) && v.InputName is null;
        var canvas = v.Stage?.Canvas is { Boards.Count: > 0 } c ? c : null;
        string title = nothing ? Tr("새 작업", "New job") : v.Started ? LabHomeBlocks.Title(v.Session) : v.InputName ?? LabHomeBlocks.Title(v.Session);
        top.Show(nothing ? null : v.Session, title, v.Started ? [.. v.BarTools, .. owner.MoreTools(v)] : [], canvas);
        bool asks = v.FollowUpHint is not null;
        // a run that ended without a result has nothing to ask about, but its 작업 기록 is still opened from here
        bool told = asks || (v is { Started: true, Busy: false } && LabChat.Of(v.Session).Entries.Count > 0);
        floating.Visibility = told ? Visibility.Visible : Visibility.Collapsed;
        ask.Visibility = asks ? Visibility.Visible : Visibility.Collapsed;
        if (!told) return;
        if (asks) ask.Show(v);
        answer.Show(v.Session, owner.Asking);
    }

    /// The name of the job on screen is typed into in the top line; another's where it is listed.
    public void Rename(LabSession s)
    {
        if (atHome) home.Rename(s.Id);
        else if (view?.Session.Id == s.Id) top.Rename();
        else rail.Rename(s.Id);
    }

    public void FocusAsk() => ask.FocusBox();

    public bool AskFocused => ask.IsKeyboardFocusWithin;

    public void ShowFiles() => ask.ShowFiles();

    // ── 작업 기록 ───────────────────────────────────────────────────────────────────────────────────

    public void ToggleHistory()
    {
        if (HistoryOpen)
        {
            CloseHistory();
            return;
        }
        if (view is not { } v) return;
        history.Show(LabChat.Of(v.Session));
        history.Visibility = historyBox.Visibility = Visibility.Visible;
    }

    public void CloseHistory()
    {
        history.Show(null);
        history.Visibility = historyBox.Visibility = Visibility.Collapsed;
    }

    /// Esc and Ctrl+F as the page has them now: true when taken.
    public bool OnKey(Key key, bool ctrl)
    {
        if (atHome)
        {
            if (home.OnKey(key, ctrl)) return true;
            if (key != Key.Escape || view is null) return false;
            Show(view); // back to the job 모두 보기 was opened over
            return true;
        }
        switch (key)
        {
            case Key.F when ctrl:
                owner.ShowJobs(search: true);
                return true;
            case Key.Escape when HistoryOpen:
                CloseHistory();
                return true;
            default:
                return false;
        }
    }

    /// Another theme or accent: what draws itself or marks with StudioInk is drawn again.
    public void Repaint()
    {
        rail.Clear();
        view?.Stage?.Restyle(); // also while another page shows: its drawing does not follow the theme by itself
        if (!IsVisible) return;
        PaintRail();
        Parts();
    }

    /// The account's numbers came anew: 모두 보기 says what is left of it.
    public void PaintUsage() => home.PaintUsage();

    /// The conversations show in its place: its pictures leave memory until Show has them read again.
    public void Rest()
    {
        view?.Stage?.Canvas.Rest();
        home.Leave();
        rail.Clear();
        thumbs.Clear();
    }

    /// The pictures leave memory: the window goes.
    public void Let()
    {
        Leave();
        home.Leave();
        thumbs.Clear();
    }

    // ── QA ──────────────────────────────────────────────────────────────────────────────────────

    internal LabChatPanel HistoryForQa => history;

    internal bool AsksForQa => floating.IsVisible && ask.IsVisible;

    internal bool OffersHistoryForQa => answer.IsVisible;
}
