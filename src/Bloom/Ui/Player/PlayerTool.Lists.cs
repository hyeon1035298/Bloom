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
    /// In a row of the queue: what its words take at least, where they begin after the number, and the room round them.
    private const double SongHigh = 39, NumberWide = 28;
    private static readonly Thickness SongPad = new(14, 5, 6, 4);

    /// The keys at the end of a row, and another app's cover.
    private const double RowKeySize = 30, RowCover = 36;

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
        var said = Theme.T("", 12.5, Ink.TextDim);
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
            others.Children.Add(ToolUi.Empty(Tr("재생 중인 다른 앱이 없습니다. Spotify나 브라우저에서 재생하면 여기에 나옵니다", "No other apps playing. Play audio in Spotify or a browser to see it here"), Ink));
            return;
        }
        foreach (var s in all)
        {
            var row = new Grid();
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
                Margin = new Thickness(0, 0, 10, 0),
                Background = img is null ? Ink.Tile : CoverBrush.Of(img),
                Child = img is null ? glyph : null,
            });
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(ToolWords.Name(s.Title, look: Ink));
            text.Children.Add(ToolWords.Detail(Join(OtherApps.NameOf(s.App), s.Artist), Ink));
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
            others.Children.Add(ToolUi.Row(row, null, look: Ink));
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
                list.Items.Add(ToolUi.Empty(Tr($"{name}에서 재생 중입니다. 대기열은 {name}에서 보세요", $"Playing in {name}. View queue in {name}"), Ink));
                return;
            }
            list.Items.Add(ToolUi.Empty(Tr("재생할 파일을 찾아보세요", "Find a file to play"), Ink));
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

    /// A row of the queue: its number (in the song that is on, bars that move), its title and artist, and what takes it out.
    private FrameworkElement SongRow((Track song, int at, bool on) entry)
    {
        var (t, at, on) = entry;
        var row = new Grid { MinHeight = SongHigh };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(NumberWide) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (on) row.Children.Add(bars = new PlayingBars(Ink.Text) { Playing = MusicPlayer.IsPlaying, HorizontalAlignment = HorizontalAlignment.Left });
        else row.Children.Add(Theme.T((at + 1).ToString(), 13, Ink.TextFaint, null, false));
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        SongWords(text, t, on);
        Grid.SetColumn(text, 1);
        row.Children.Add(text);
        if (!on)
        {
            var remove = RowKey(G.Close, Tr("대기열에서 빼기", "Remove from Queue"), () => MusicPlayer.Remove(at));
            Grid.SetColumn(remove, 2);
            row.Children.Add(remove);
        }
        var whole = ToolUi.Row(row, () => MusicPlayer.PlayAt(at), t.Title, Ink, on);
        whole.Padding = SongPad;
        return whole;
    }

    /// A key at the end of a row.
    private static GlyphKey RowKey(char glyph, string tip, Action click) =>
        new(glyph, tip, click, Ink, 12) { Width = RowKeySize, Height = RowKeySize, VerticalAlignment = VerticalAlignment.Center };

    /// A queue row's title and the artist under it (the current song in heavier type).
    private static void SongWords(StackPanel text, Track t, bool on)
    {
        text.Children.Clear();
        text.Children.Add(ToolWords.Name(t.Title, on, Ink));
        if (t.Artist.Length > 0) text.Children.Add(ToolWords.Detail(t.Artist, Ink));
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
            shelfRows.Children.Add(ToolUi.Empty(Tr("저장한 재생목록이 없습니다. 대기열에 곡을 넣고 이름을 붙여 저장하세요", "No saved playlists. Add tracks to the queue and save with a name"), Ink));
            return;
        }
        foreach (var saved in all)
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var glyph = Theme.Glyph(PlayerGlyph.List, 11, Ink.TextFaint);
            glyph.VerticalAlignment = VerticalAlignment.Center;
            glyph.Margin = new Thickness(0, 0, 10, 0); // as after another app's picture
            row.Children.Add(glyph);
            var text = new StackPanel();
            text.Children.Add(ToolWords.Name(saved.Name, look: Ink));
            text.Children.Add(ToolWords.Detail(Tr($"{saved.Count}곡", $"{saved.Count} tracks"), Ink));
            Grid.SetColumn(text, 1);
            row.Children.Add(text);
            var add = RowKey(G.Add, Tr("대기열에 추가", "Add to Queue"), () => AddList(saved));
            var delete = RowKey(G.Delete, Tr("삭제 (휴지통으로)", "Delete (Move to Recycle Bin)"), () => DeleteList(saved));
            Grid.SetColumn(add, 2);
            Grid.SetColumn(delete, 3);
            row.Children.Add(add);
            row.Children.Add(delete);
            row.ToolTip = saved.Path;
            shelfRows.Children.Add(ToolUi.Row(row, () => PlayList(saved), saved.Name, Ink));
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
        Tell(Playlists.Delete(saved) ? Tr($"‘{saved.Name}’ 휴지통으로 이동", $"Moved ‘{saved.Name}’ to Recycle Bin") : Tr("삭제 실패", "Delete failed"));
        FillShelf();
        Refresh();
    }
}
