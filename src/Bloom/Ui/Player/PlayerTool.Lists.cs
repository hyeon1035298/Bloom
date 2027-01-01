using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.App;
using Bloom.Music;
using Bloom.Search;

namespace Bloom.Ui;

/// The lists under the song: the queue, Bloom's 재생목록, and what plays in 다른 앱.
internal sealed partial class PlayerTool
{
    /// A row of the lists: how high it is within its padding, from one to the next, and what stands before the words, in the
    /// width of another app's cover.
    private const double RowHigh = 35, RowGap = 3, RowCover = 28, LeadGap = 10;
    private static readonly Thickness RowPad = new(9, 5, 5, 5);

    /// The keys at the end of a row, and its words.
    private const double RowKeySize = 28, NameSize = 13, NameHigh = 18, DetailSize = 12, DetailHigh = 16;

    private readonly Segmented tabs;
    private readonly ScrollViewer scroll;

    // ── 대기열 ──
    private readonly ToolRows<(Track song, int at, bool on)> list;
    private string listKey = "";
    private int listVersion = -1;

    /// The queue as last shown. A change of song or tags only redraws the rows it affects.
    private readonly ObservableCollection<(Track song, int at, bool on)> queueRows = [];

    /// In the row of the song that is on.
    private PlayingBars? bars;

    // ── 재생목록 ──
    private readonly StackPanel shelf = new();
    private readonly StackPanel shelfRows = new();
    private readonly FrameworkElement saveField;
    private readonly TextBox saveBox;
    private readonly TextBlock shelfNote;
    private int shelfCount;

    // ── 다른 앱 ──
    private readonly StackPanel others = new();
    private string othersKey = "";

    private bool OnShelf => tabs.Value == "lists";

    private bool OnApps => tabs.Value == "apps";

    /// 재생목록: a name to save the queue under, what came of the last thing done here, and the rows.
    private (FrameworkElement field, TextBox box, TextBlock note) Shelf()
    {
        var (field, box) = ToolUi.Field(Tr("대기열을 저장할 이름", "Name to save queue as playlist"), 13, SaveList, Ink);
        field.Margin = new Thickness(0, 0, 0, 6);
        box.KeyDown += (_, e) =>
        {
            if (e.Key != System.Windows.Input.Key.Enter) return;
            e.Handled = true;
            if (!e.IsRepeat) SaveList();
        };
        var said = Theme.T("", TextSize.Aside, Ink.TextDim);
        said.TextWrapping = TextWrapping.Wrap;
        said.TextTrimming = TextTrimming.None;
        said.Margin = new Thickness(10, 0, 10, 6);
        said.Visibility = Visibility.Collapsed;
        shelf.Children.Add(field);
        shelf.Children.Add(said);
        shelf.Children.Add(shelfRows);
        return (field, box, said);
    }

    /// The way to files that can be played, while there is none on.
    private SmoothBorder Find()
    {
        var find = ActionButton.Make(Tr("파일 찾기", "Find files"), () => findMusic?.Invoke(), Ink);
        find.Margin = default;
        ((InvokeBorder)find).TakeKeyboard();
        return find;
    }

    /// The lists' scroll bars (ThinTrack). A copy: what lies in resources is frozen.
    private void InkThumbs() => board.Resources["AL.Thumb"] = Ink.Thumb.CloneCurrentValue();

    /// The style changed: a tab not shown is in no window.
    private void RestyleRows()
    {
        foreach (var rows in new FrameworkElement[] { list, shelfRows, others }) Restyles.Walk(rows);
    }

    private void ShowLists()
    {
        bool direct = !MusicPlayer.External;
        tabs.Visibility = direct ? Visibility.Visible : Visibility.Collapsed;
        queueTitle.Visibility = direct ? Visibility.Collapsed : Visibility.Visible;
        if (!direct && tabs.Value != "queue") tabs.Set("queue");
        saveField.Visibility = MusicPlayer.Queue.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        list.Visibility = OnShelf || OnApps ? Visibility.Collapsed : Visibility.Visible;
        scroll.Visibility = OnShelf || OnApps ? Visibility.Visible : Visibility.Collapsed;
        scroll.Content = OnApps ? others : shelf;
        count.Text = !direct || OnApps ? "" : OnShelf ? Tr($"{shelfCount}개", $"{shelfCount}") : Tr($"{MusicPlayer.Queue.Items.Count}곡", $"{MusicPlayer.Queue.Items.Count} tracks");
        FillQueue();
        FillOthers();
        if (bars is not null) bars.Playing = MusicPlayer.IsPlaying;
    }

    /// 다른 앱: every app that tells Windows a song, with its picture, its name and its buttons. Rebuilt when one changes.
    private void FillOthers()
    {
        var all = OtherApps.Sessions;
        string key = string.Join("\n", all.Select(s => $"{s.SessionKey}|{s.Title}|{s.Artist}|{s.Status}|{s.CanPrevious}{s.CanToggle}{s.CanNext}|{NowPlaying.CoverKey(OtherApps.ArtOf(s), OtherApps.ArtSettled(s))}"));
        if (key == othersKey) return;
        // the rows drawn before stay until the pictures are back (Settling): the same list then needs no new rows at all, but
        // for what a press changes
        if (othersKey.Length > 0 && Settling && !NowPlaying.Pressing && all.Any(s => OtherApps.ArtOf(s) is null)) return;
        othersKey = key;
        others.Children.Clear();
        if (all.Count == 0)
        {
            others.Children.Add(EmptyState.Small(Tr("재생 중인 다른 앱 없음", "No other apps playing"), Tr("Spotify나 브라우저에서 곡을 재생하세요", "Play audio in Spotify or a browser to see it here"), Ink));
            return;
        }
        foreach (var s in all)
        {
            var row = new Grid { MinHeight = RowHigh };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (int i = 0; i < 3; i++) row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var img = OtherApps.ArtOf(s);
            var glyph = Theme.Glyph(PlayerGlyph.Music, 13, Ink.TextFaint);
            glyph.HorizontalAlignment = HorizontalAlignment.Center;
            glyph.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(new SmoothBorder
            {
                Width = RowCover,
                Height = RowCover,
                Role = () => Radii.App(RowCover),
                Margin = new Thickness(0, 0, LeadGap, 0),
                Background = img is null ? Ink.Tile : CoverBrush.Of(img),
                Child = img is null ? glyph : null,
            });
            var text = Words(s.Title, Join(OtherApps.NameOf(s.App), s.Artist));
            Grid.SetColumn(text, 1);
            row.Children.Add(text);
            var buttons = new (char glyph, string tip, PlayerOp op, bool on)[]
            {
                (PlayerGlyph.Previous, Tr("이전 곡", "Previous Track"), PlayerOp.Previous, s.CanPrevious),
                (s.Status == MediaStatus.Playing ? PlayerGlyph.Pause : PlayerGlyph.Play, Tr("재생 또는 일시정지", "Play or pause"), PlayerOp.Toggle, s.CanToggle),
                (PlayerGlyph.Next, Tr("다음 곡", "Next Track"), PlayerOp.Next, s.CanNext),
            };
            for (int i = 0; i < buttons.Length; i++)
            {
                var (g, tip, op, on) = buttons[i];
                var b = RowKey(g, tip, () => NowPlaying.Press(s, op));
                Usable(b, on);
                Grid.SetColumn(b, 2 + i);
                row.Children.Add(b);
            }
            others.Children.Add(Spaced(ToolUi.Row(row, null, look: Ink)));
        }
    }

    private void ShowTab()
    {
        if (OnShelf) FillShelf();
        Refresh();
    }

    /// A tab ("queue", "lists", "apps"), as a click on it would (QA).
    public void ShowTab(string tab)
    {
        ShowList(true);
        tabs.Set(tab);
        ShowTab();
    }

    /// The queue (direct): the songs, the one on marked; a click plays it, ✕ takes it out.
    private void FillQueue()
    {
        var q = MusicPlayer.Queue;
        bool direct = !MusicPlayer.External;
        string key = direct || MusicPlayer.HasSong ? MusicPlayer.Way : MusicPlayer.Way + ":idle";
        if (key == listKey && (!direct || q.Version == listVersion)) return;
        listKey = key;
        listVersion = q.Version;
        if (!direct || q.Items.Count == 0)
        {
            list.ItemsSource = null;
            list.Items.Clear();
            queueRows.Clear();
            if (!direct) queueTitle.Text = Tr("대기열", "Queue");
            if (!direct && MusicPlayer.HasSong)
            {
                string name = PlayerWays.NameOf(MusicPlayer.Way);
                list.Items.Add(EmptyState.Small(Tr($"{name}에서 재생 중", $"Playing in {name}"), Tr($"대기열은 {name}에서 보세요", $"View queue in {name}"), Ink));
                return;
            }
            list.Items.Add(EmptyState.Small(Tr("비어 있음", "Empty"), Tr("재생할 파일을 찾아보세요", "Find a file to play"), Ink));
            if (findMusic is not null)
            {
                var find = Find();
                find.HorizontalAlignment = HorizontalAlignment.Center;
                find.Margin = new Thickness(0, 12, 0, 0);
                list.Items.Add(find);
            }
            return;
        }
        while (queueRows.Count > q.Items.Count) queueRows.RemoveAt(queueRows.Count - 1);
        for (int i = 0; i < q.Items.Count; i++)
        {
            bool on = i == q.Index;
            if (i >= queueRows.Count) queueRows.Add((q.Items[i], i, on));
            else if (queueRows[i].on != on || !ReferenceEquals(queueRows[i].song, q.Items[i])) queueRows[i] = (q.Items[i], i, on);
        }
        if (list.ItemsSource is null)
        {
            list.Items.Clear();
            list.ItemsSource = queueRows;
        }
    }

    /// A row of the queue: its number (in the song that is on, bars that move), its title and artist, how long it is where that
    /// is known, and what takes it out.
    private FrameworkElement SongRow((Track song, int at, bool on) entry)
    {
        var (t, at, on) = entry;
        var row = new Grid { MinHeight = RowHigh };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(RowCover + LeadGap) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(RowKeySize) }); // kept free where there is no key, so that the lengths end on one line
        if (on) row.Children.Add(bars = new PlayingBars(Ink.Text) { Playing = MusicPlayer.IsPlaying, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, LeadGap, 0) });
        else
        {
            var number = Figures();
            number.Text = (at + 1).ToString();
            number.TextAlignment = TextAlignment.Center;
            number.Margin = new Thickness(0, 0, LeadGap, 0);
            row.Children.Add(number);
        }
        var text = Words(t.Title, t.Artist);
        Grid.SetColumn(text, 1);
        row.Children.Add(text);
        if (Track.ValidDuration(t.Duration))
        {
            var length = Figures();
            length.Text = MusicPlayer.Clock(TimeSpan.FromSeconds(t.Duration));
            length.Margin = new Thickness(LeadGap, 0, 4, 0);
            Grid.SetColumn(length, 2);
            row.Children.Add(length);
        }
        if (!on)
        {
            var remove = RowKey(G.Close, Tr("대기열에서 빼기", "Remove from Queue"), () => MusicPlayer.Remove(at));
            Grid.SetColumn(remove, 3);
            row.Children.Add(remove);
        }
        return Spaced(ToolUi.Row(row, () => MusicPlayer.PlayAt(at), t.Title, Ink, on));
    }

    /// A row of any of the lists with its room, a little apart from the next.
    private static SmoothBorder Spaced(SmoothBorder row)
    {
        row.Padding = RowPad;
        row.Margin = new Thickness(0, 0, 0, RowGap);
        return row;
    }

    /// A key at the end of a row.
    private static GlyphKey RowKey(char glyph, string tip, Action click) =>
        new(glyph, tip, click, Ink, 12) { Width = RowKeySize, Height = RowKeySize, VerticalAlignment = VerticalAlignment.Center };

    /// A row's name and, where there is any, what is said about it under it.
    private static StackPanel Words(string name, string detail)
    {
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(TutorialParts.Lines(Theme.T(name, NameSize, Ink.Text, Theme.Medium), NameHigh));
        if (detail.Length > 0) text.Children.Add(TutorialParts.Lines(Theme.T(detail, DetailSize, Ink.TextFaint), DetailHigh));
        return text;
    }

    // ── 재생목록 ────────────────────────────────────────────────────────────────────────────────
    /// Bloom's playlists: a click plays one in place of the queue, ＋ adds it after the queue, the bin sends it to the
    /// Recycle Bin. Built when the tab opens and after a change (the name being typed stays).
    private void FillShelf()
    {
        shelfRows.Children.Clear();
        var all = Playlists.All();
        shelfCount = all.Count;
        if (all.Count == 0)
        {
            shelfRows.Children.Add(EmptyState.Small(Tr("저장한 재생목록 없음", "No saved playlists"), Tr("대기열에 곡을 넣고 이름을 붙여 저장하세요", "Add tracks to the queue and save it with a name"), Ink));
            return;
        }
        foreach (var saved in all)
        {
            var row = new Grid { MinHeight = RowHigh };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(RowCover + LeadGap) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var glyph = Theme.Glyph(PlayerGlyph.List, 15, Ink.TextDim);
            glyph.Margin = new Thickness(0, 0, LeadGap, 0); // in the middle of the place of another app's picture
            row.Children.Add(glyph);
            var text = Words(saved.Name, Tr($"{saved.Count}곡", $"{saved.Count} tracks"));
            Grid.SetColumn(text, 1);
            row.Children.Add(text);
            var add = RowKey(G.Add, Tr("대기열에 추가", "Add to Queue"), () => AddList(saved));
            var delete = RowKey(G.Delete, Tr("휴지통으로 보내기", "Move to Recycle Bin"), () => DeleteList(saved));
            Grid.SetColumn(add, 2);
            Grid.SetColumn(delete, 3);
            row.Children.Add(add);
            row.Children.Add(delete);
            row.ToolTip = saved.Path;
            shelfRows.Children.Add(Spaced(ToolUi.Row(row, () => PlayList(saved), saved.Name, Ink)));
        }
    }

    private void Tell(string text)
    {
        shelfNote.Text = text;
        shelfNote.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SaveList()
    {
        string name = saveBox.Text.Trim();
        if (Playlists.FileName(name) is not { } file)
        {
            Tell(Tr("이름 필요", "Name required"));
            return;
        }
        bool replaced = File.Exists(Path.Combine(Playlists.Folder, file + ".m3u8"));
        int songs = MusicPlayer.Queue.Items.Count;
        if (Playlists.Save(name, MusicPlayer.Queue.Items) is null)
        {
            Tell(Tr("저장하지 못했습니다. 재생목록 폴더에 쓸 수 없습니다", "Save failed. Cannot write to playlists folder"));
            return;
        }
        saveBox.Clear();
        Tell(replaced ? Tr($"‘{file}’ 바꿔 저장 ({songs}곡)", $"Overwrote ‘{file}’ ({songs} tracks)") : Tr($"‘{file}’ 저장 ({songs}곡)", $"Saved ‘{file}’ ({songs} tracks)"));
        FillShelf();
        Refresh();
    }

    private void PlayList(Playlists.Saved saved)
    {
        Tell("");
        if (!MusicPlayer.OpenPlaylist(saved.Path)) return;
        tabs.Set("queue");
        ShowTab();
    }

    private void AddList(Playlists.Saved saved)
    {
        int before = MusicPlayer.Queue.Items.Count;
        if (MusicPlayer.OpenPlaylist(saved.Path, true)) Tell(Tr($"‘{saved.Name}’ {MusicPlayer.Queue.Items.Count - before}곡 대기열에 추가", $"Added {MusicPlayer.Queue.Items.Count - before} tracks from ‘{saved.Name}’ to queue"));
    }

    private void DeleteList(Playlists.Saved saved)
    {
        Tell(Playlists.Delete(saved) ? Tr($"‘{saved.Name}’ 휴지통으로 보냄", $"Moved ‘{saved.Name}’ to Recycle Bin")
            : Tr("휴지통으로 보내지 못했습니다. 파일을 쓰는 앱을 닫고 권한을 확인한 뒤 다시 시도하세요", "Could not move to Recycle Bin. Close any app using the file, check permissions, and try again"));
        FillShelf();
        Refresh();
    }
}
