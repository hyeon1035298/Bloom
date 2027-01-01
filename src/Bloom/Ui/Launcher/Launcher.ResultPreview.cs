using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// A typed search with the chosen result beside it (Ui\Preview\ResultPane.cs): the list at the left, the preview at the
/// right, in a launcher wide enough for both. The home never splits. The list is drawn first; the preview follows for the
/// row the selection rests on, so typing and holding an arrow key cost nothing more than the list.
internal sealed partial class Launcher
{
    /// The body's width a search needs for its preview (before Bloom's zoom): under it a row beside the preview would have
    /// less room than a list alone in the smallest launcher, and the list stays alone.
    internal const double ResultsSplitFrom = 900;

    /// How long the selection rests on a row before its preview is made: longer than an arrow key held takes for the next
    /// row, and short enough to come with the row.
    internal const int PreviewRestMs = 60;

    /// A shorter body would leave only a sliver of the picture between the head and the extra buttons.
    private const double WindowStepsFrom = 320;

    /// Whether a search with `typed` in its line stands beside its preview, `width` wide.
    internal static bool SplitsResults(Mode view, string typed, double width) => view == Mode.Root && width >= ResultsSplitFrom && !string.IsNullOrWhiteSpace(typed);

    /// The typed search shows its preview: a row then leaves to it what tells nothing apart in the list.
    internal bool ResultsBeside => SplitsResults(Mode, box.Text, body.ActualWidth > 0 ? body.ActualWidth : Width / Theme.Scale);

    /// The switcher shows the same single-window preview as a search, even in a narrow launcher.
    private bool UsesResultPane => Mode == Mode.Windows || ResultsBeside;

    private ResultPane? resultPane; // made for the first search
    private readonly DispatcherTimer previewRest = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(PreviewRestMs) };

    private void WireResultPreview()
    {
        previewRest.Tick += (_, _) =>
        {
            previewRest.Stop();
            if (!IsShowing || Selected is not { } item) return;
            if (Mode == Mode.Notes) PutNote(item);
            else if (UsesResultPane) ShowResult(item);
        };
        // made wider or narrower with a search open: its rows and columns are the other kind's then
        body.SizeChanged += (_, e) =>
        {
            if (IsShowing && Mode == Mode.Root && Split != SplitShown) Dispatcher.BeginInvoke(() => Refresh(true), DispatcherPriority.Background);
            if (IsShowing && Mode == Mode.Windows && (e.PreviousSize.Height < WindowStepsFrom) != (e.NewSize.Height < WindowStepsFrom))
                ShowPreview(Selected);
        };
    }

    private bool SplitShown => previewFrame.Visibility == Visibility.Visible;

    /// The preview of the row chosen now: a search's once the selection rests, a view's own at once. null clears both.
    private void ShowPreview(ResultItem? item)
    {
        previewRest.Stop();
        if (Mode == Mode.Notes)
        {
            RestOnNote(item);
            return;
        }
        if (item is not null && IsShowing && UsesResultPane)
        {
            // The picture and its menu still belong to the previous row until the arrows come to rest.
            if (resultPane is not null) resultPane.IsHitTestVisible = resultPane.ShownId == item.Id;
            previewRest.Start();
            return;
        }
        ClearResult();
        ShowDetail(item);
    }

    private void ClearResult()
    {
        followed = null;
        if (resultPane is null) return;
        resultPane.Show(null, null);
        Turn(preview);
    }

    /// Files and symbols have the preview the file search and the emoji have; every other result its own.
    private void ShowResult(ResultItem item)
    {
        shownFor = (item.Id, box.Text);
        if (item.ReadDetail is not null || item.Kind == ItemKind.Symbol)
        {
            ClearResult();
            ShowDetail(item);
            return;
        }
        ShowDetail(null); // a video stops
        resultPane ??= MakeResultPane();
        ResultPreview? p = null;
        try
        {
            p = Engine.Preview(item, box.Text);
            // The same steps are still in the window's menu and on their keys.
            if (Mode == Mode.Windows && body.ActualHeight < WindowStepsFrom) p.Steps.Clear();
        }
        catch (Exception e)
        {
            Log.Error("preview " + item.Id, e);
        }
        resultPane.Show(p, item);
        resultPane.IsHitTestVisible = true;
        Turn(resultPane);
        if (p is not null) Follow(p, () => resultPane.Show(p, item));
    }

    private ResultPreview? followed; // the preview that waits for what is still read; null: none does

    /// Rows a preview still has to read (an app's recent files) are put in once they are there, while that preview stands.
    private async void Follow(ResultPreview p, Action again)
    {
        followed = p;
        if (p.Coming is not { } read) return;
        try
        {
            if (!ReferenceEquals(followed, p) || await read() is not { } rows || !ReferenceEquals(followed, p)) return;
            p.Inside.Insert(0, rows);
            again();
        }
        catch (Exception e)
        {
            Log.Error("preview follows", e);
        }
    }

    /// How long the chosen result's preview takes to be made and laid out anew, in ms (QA).
    internal double PreviewCostForQa()
    {
        if (Selected is not { } item) return 0;
        ClearResult();
        UpdateLayout();
        var time = System.Diagnostics.Stopwatch.StartNew();
        ShowResult(item);
        UpdateLayout();
        return time.Elapsed.TotalMilliseconds;
    }

    /// `shown` alone stands in the frame; null: nothing does.
    private void Turn(FrameworkElement? shown)
    {
        foreach (UIElement page in previews.Children) page.Visibility = page == shown ? Visibility.Visible : Visibility.Collapsed;
    }

    private ResultPane MakeResultPane()
    {
        var pane = new ResultPane { Primary = () => RunShown(null), Step = RunShown, Pressed = RunInside, MenuAsked = MenuInside };
        previews.Children.Add(pane);
        return pane;
    }

    private (string? Id, string Typed) shownFor; // the result a search's preview stands for, and the line that found it
    private bool PreviewCurrent => !FilesOnTheirWay && (!previewRest.IsEnabled || (Selected?.Id, box.Text) == shownFor);

    /// The buttons in both previews that run the chosen row (null) or a step of it, the step itself: several of a result's
    /// may have no keys to tell them apart by. Until that row has its own preview the last one still stands there, and a
    /// press on it does nothing. A row of the same id found by another line is another one (음량 10, then 음량 100); the
    /// same row drawn again is not.
    private void RunShown(ActionItem? step)
    {
        if (!PreviewCurrent) return;
        if (step is null) RunSelected(null);
        else RunAction(step);
    }

    private void MenuInside(ResultItem item)
    {
        if (PreviewCurrent) OpenActions(item);
    }

    /// Something inside the chosen result (a note, a clip, a timer) was clicked: run as its own row runs it.
    private void RunInside(ResultItem item)
    {
        if (!PreviewCurrent || item.Run is not { } run) return;
        if (!item.StayOpen) Dismiss();
        try
        {
            run();
        }
        catch (Exception e)
        {
            Log.Error("run " + item.Id, e);
        }
    }

    /// The file preview and, from the first search and the first note on, the results' one and the note's: the frame holds all.
    private readonly Grid previews = new();

    /// The list offers to ask AI the line typed (Tab).
    private bool CanAsk => sections.Exists(s => s.Fallback && s.Items.Exists(i => i.Id == Engine.AskId));

    /// A command beside a preview or a home icon whose label is out of sight says what Enter opens.
    internal static string NamedPrimary(ResultItem selected, bool hidden = false)
    {
        const int titleShown = 20;
        return (hidden || selected.Data is SysEntry { Kind: "cmd" }) && selected.PrimaryLabel == Tr("열기", "Open")
            ? Tr($"{ClipText(selected.Title, titleShown)} 열기", $"Open {ClipText(selected.Title, titleShown)}")
            : selected.PrimaryLabel;
    }
}
