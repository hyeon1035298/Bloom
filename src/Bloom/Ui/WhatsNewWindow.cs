using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Shell;
using System.Windows.Threading;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// 바뀐 점: the first start after an update (ReleaseNotes.JustUpdated) and 설정 › 정보 show a version's notes from
/// GitHub, what is written between two pictures selectable like a chat answer (Markdown.Pieces); the list at the top
/// picks another version, whose notes come when it is picked.
/// 확인 (Enter / Esc) closes it; GitHub에서 보기 opens the release page. It doesn't take the focus when it comes up on its
/// own. The notes' pictures (![alt](address)) come from their GitHub address one after another from the top down, while
/// their alt text holds the place, and stay that text when they can't be had. A picture's link to
/// bloom://settings/<page> opens that settings page.
internal sealed class WhatsNewWindow : SheetWindow
{
    private const string SettingsLink = "bloom://settings/";

    /// Wide and high enough for a picture of a whole window with its words still to be read.
    private const double Wide = 880, NotesHigh = 620;

    /// The heading, the line under it and the buttons, with the room round them: the notes scroll, not the window.
    private const double AroundNotes = 200;

    private readonly string current;
    private readonly bool listed; // the version list came (else the window says the notes couldn't be had)
    private readonly Action<string>? openSettings;
    private readonly ScrollViewer scroll;
    private CancellationTokenSource? shown; // the shown version's notes and pictures on their way: cut off by another version or closing

    /// `versions`: ReleaseNotes.Versions' list, null when it couldn't be had (the window says so).
    public WhatsNewWindow(string current, List<string>? versions, Action<string>? openSettings = null)
        : base(null, "", Tr("이번 버전의 변경 사항", "What's new in this version"), Wide)
    {
        this.current = current;
        listed = versions is not null;
        versions ??= new();
        this.openSettings = openSettings;
        string first = versions.Contains(current) || versions.Count == 0 ? current : versions[0];
        Dropdown? pick = null;
        if (versions.Count > 1)
        {
            pick = new Dropdown(versions.Select(v => (v, v == current ? Tr($"{v}, 설치됨", $"{v}, installed") : v, (string?)null)).ToArray(), first) { Margin = new Thickness(16, 0, 0, 0) };
            pick.Picked += v => _ = Show(v);
            WindowChrome.SetIsHitTestVisibleInChrome(pick, true);
            Body.Children.Remove(Heading);
            var top = new DockPanel();
            DockPanel.SetDock(pick, Dock.Right);
            top.Children.Add(pick);
            top.Children.Add(Heading);
            Body.Children.Insert(0, top);
        }
        scroll = new ScrollViewer
        {
            MaxHeight = Math.Min(NotesHigh, Math.Max(120, Most - AroundNotes)),
            Margin = new Thickness(0, 16, 0, 0),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false,
            Template = Launcher.ThinScroll(),
        };
        Body.Children.Add(scroll);
        Actions(ActionButton.Step(Tr("GitHub에서 보기", "View on GitHub"), () => Launch.Open(Updates.Page), ButtonTone.Plain),
            ActionButton.Step(Tr("확인", "OK"), Close));
        _ = Show(first);

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Escape) || pick is { IsOpen: true } || (e.Key == Key.Enter && TutorialParts.TakesEnter(Keyboard.FocusedElement))) return; // an open list takes its keys
            Close();
            e.Handled = true;
        };
        Closed += (_, _) => shown?.Cancel();
    }

    /// QA: a version's notes with their pictures, as the list at the top picks them, and what they scroll in.
    public Task ShowForQa(string version) => Show(version);

    public ScrollViewer NotesForQa => scroll;

    /// `version`'s notes in place of the shown ones, fetched now (or this run's copy).
    private async Task Show(string version)
    {
        shown?.Cancel();
        shown?.Dispose();
        shown = new CancellationTokenSource();
        var cut = shown.Token;
        bool mine = version == current;
        Title = Tr($"Bloom {version} 바뀐 점", $"Bloom {version} what's new");
        Heading.Text = mine ? Tr($"Bloom {version} 업데이트 완료", $"Updated to Bloom {version}") : "Bloom " + version;
        Description.Visibility = mine ? Visibility.Visible : Visibility.Collapsed;
        string? notes = null;
        if (listed)
        {
            scroll.Content = Theme.T(Tr("불러오는 중…", "Loading…"), 13, Theme.P.TextFaint);
            notes = await ReleaseNotes.For(version) ?? Tr("이번 버전의 변경 기록 없음", "No release notes for this version");
            if (cut.IsCancellationRequested) return; // another version was picked meanwhile, or the window closed
        }
        notes ??= Tr("변경 기록을 불러오지 못했습니다. 인터넷 연결을 확인하거나 GitHub에서 보세요.", "Could not load release notes. Check your internet connection or view them on GitHub.");
        var pictures = new List<(Border Place, Uri Url, MdSpan Span)>();
        var page = new StackPanel();
        KeyboardNavigation.SetTabNavigation(page, KeyboardNavigationMode.Once); // all the text is one stop
        scroll.Content = page;
        scroll.ScrollToTop();
        foreach (var piece in Markdown.Pieces(notes, Open, span => Picture(span, pictures)))
        {
            if (piece.Parent is null) page.Children.Add(piece); // else more of the text already there
            if (page.DesiredSize.Height < scroll.MaxHeight)
            {
                // what the window shows at first goes in at once, or it would be seen growing
                page.Measure(new Size(Math.Min(Wide, MaxWidth) - 2 * Pad, double.PositiveInfinity));
                continue;
            }
            // the rest a piece at a time: all of a long version's notes at once would hold up typing for a second
            await Dispatcher.Yield(DispatcherPriority.Background);
            if (cut.IsCancellationRequested) return;
        }
        foreach (var (place, url, span) in pictures)
        {
            await Load(place, url, span, cut);
            if (cut.IsCancellationRequested) return;
        }
    }

    private void Open(string link)
    {
        // the notes link to settings pages and to web pages only: any other scheme would start whatever program claimed it
        if (!link.StartsWith(SettingsLink, StringComparison.OrdinalIgnoreCase)) Browser.Web.Open(link);
        else openSettings?.Invoke(link[SettingsLink.Length..]);
    }

    /// The place of the picture `span` names, with its alt text until it has come (it stays that text when it can't be had
    /// or read). Null for a picture with no https address, nor one beside the notes (the notes show its alt text).
    private static FrameworkElement? Picture(MdSpan span, List<(Border Place, Uri Url, MdSpan Span)> pictures)
    {
        if (!Uri.TryCreate(span.Source, UriKind.Absolute, out var url)
            || url.Scheme != Uri.UriSchemeHttps && !url.AbsoluteUri.StartsWith(ReleaseNotes.Base, StringComparison.Ordinal)) return null;
        var alt = Theme.T(span.Text, TextSize.Aside, Theme.P.TextFaint, Theme.Regular, false);
        alt.TextWrapping = TextWrapping.Wrap;
        var place = new Border { Child = alt };
        pictures.Add((place, url, span));
        return place;
    }

    private async Task Load(Border place, Uri url, MdSpan span, CancellationToken cut)
    {
        byte[] bytes;
        try
        {
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(cut);
            wait.CancelAfter(ReleaseNotes.Wait);
            bytes = await Ai.ApiClient.Shared.GetByteArrayAsync(url, wait.Token).ConfigureAwait(true);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            if (!cut.IsCancellationRequested) Log.Write("whatsnew picture: " + e.Message);
            return;
        }
        if (cut.IsCancellationRequested) return;
        AnimatedPicture picture;
        try
        {
            picture = new AnimatedPicture(bytes) { ToolTip = span.Text.Length > 0 ? span.Text : null };
        }
        catch (Exception e) when (e is NotSupportedException or IOException or FileFormatException or System.Runtime.InteropServices.COMException)
        {
            Log.Error("whatsnew picture", e);
            return;
        }
        if (span.Link is { } link)
        {
            picture.Cursor = Cursors.Hand;
            picture.MouseLeftButtonUp += (_, e) =>
            {
                Open(link.Url);
                e.Handled = true;
            };
        }
        // what is read under it stays where it is
        double tall = scroll.ExtentHeight;
        bool passed = place.TranslatePoint(new Point(0, place.ActualHeight), scroll).Y <= 0;
        place.Child = picture;
        if (!passed) return;
        scroll.UpdateLayout();
        scroll.ScrollToVerticalOffset(scroll.VerticalOffset + scroll.ExtentHeight - tall);
    }
}
