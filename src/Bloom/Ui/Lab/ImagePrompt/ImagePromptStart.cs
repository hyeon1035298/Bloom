using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// The start panel of 그림에서 프롬프트: the reference picture (required: dropped, pasted or chosen), an example prompt and
/// a character picture (both optional), the AI's model and level, 반복 횟수 and 시작, which waits for a picture and says
/// so. It holds what was entered; the view takes it when 시작 is pressed.
internal sealed class ImagePromptStart : Grid
{
    private const double FormWidth = 380, ColumnGap = 28, ZoneHeight = 400, ExampleHeight = 96, CharacterHeight = 58, RoundsMax = 5;
    private const char PictureGlyph = (char)0xE91B; // Segoe Fluent Icons: Photo

    private readonly LabSession session;
    private readonly Window owner;
    private readonly Border zone = new() { Height = ZoneHeight, AllowDrop = true, Background = Brushes.Transparent };
    private readonly TextBox example;
    private readonly Border character = new() { Height = CharacterHeight, AllowDrop = true, Background = Brushes.Transparent, Cursor = Cursors.Hand };
    private readonly ContentControl rounds = new();
    private readonly TextBlock reason = Theme.T("", 12, Theme.P.TextFaint, Theme.Regular);
    private readonly SmoothBorder start;

    public ImagePromptStart(LabSession session, Window owner)
    {
        this.session = session;
        this.owner = owner;
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(FormWidth) });
        zone.Margin = new Thickness(0, 0, ColumnGap, 0);
        zone.Drop += (_, e) => TakeDrop(e, reference: true);
        zone.DragOver += (_, e) => Over(e);
        zone.MouseLeftButtonUp += (_, e) =>
        {
            if (Reference is null) PickReference();
            e.Handled = true;
        };
        Children.Add(zone);

        example = new TextBox
        {
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            FontFamily = Theme.Sans,
            FontSize = 13,
            Foreground = Theme.P.Text,
            CaretBrush = Theme.P.Accent,
            SelectionBrush = Theme.P.Selection,
            SelectionOpacity = 1,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Template = Launcher.BareTextBox(),
        };
        var hint = Theme.T(Tr("평소 쓰는 프롬프트를 붙여넣으면 그 말투에 맞춤", "Paste a prompt you usually write to match its style"), 13, Theme.P.TextFaint, Theme.Regular, false);
        hint.TextWrapping = TextWrapping.Wrap;
        hint.IsHitTestVisible = false;
        hint.VerticalAlignment = VerticalAlignment.Top;
        example.TextChanged += (_, _) => hint.Visibility = example.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var exampleBox = new Grid();
        exampleBox.Children.Add(hint);
        exampleBox.Children.Add(example);
        var well = new SmoothBorder { Role = () => Radii.Control(8, ExampleHeight), Background = Theme.P.Well, Height = ExampleHeight, Padding = new Thickness(11, 9, 11, 9), Child = exampleBox };

        character.Drop += (_, e) => TakeDrop(e, reference: false);
        character.DragOver += (_, e) => Over(e);
        character.MouseLeftButtonUp += (_, e) =>
        {
            if (Character is null) PickCharacter();
            e.Handled = true;
        };

        start = ActionButton.Make(Tr("시작", "Start"), true, () =>
        {
            if (Reference is not null) StartRequested?.Invoke();
        });
        start.Margin = new Thickness(0);
        start.Padding = new Thickness(22, 0, 22, 0);
        var foot = new Grid { Margin = new Thickness(0, 22, 0, 0) };
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        reason.TextWrapping = TextWrapping.Wrap;
        reason.Margin = new Thickness(0, 0, 12, 0);
        Grid.SetColumn(start, 1);
        foot.Children.Add(reason);
        foot.Children.Add(start);

        var roundsRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        roundsRow.Children.Add(Label(Tr("반복 횟수", "Repeats"), new Thickness(0, 0, 10, 0)));
        roundsRow.Children.Add(rounds);
        roundsRow.Children.Add(Label(Tr("기본 1", "Default 1"), new Thickness(10, 0, 0, 0), faint: true));
        roundsRow.ToolTip = Tr("Claude로 그릴 때 그림을 비교해 고쳐 그리는 횟수", "How many times Claude compares its drawing with the reference and redraws it");

        var form = new StackPanel();
        form.Children.Add(Heading(Tr("예시 프롬프트", "Example prompt")));
        form.Children.Add(well);
        var characterHead = Heading(Tr("캐릭터 그림", "Character picture"));
        characterHead.Margin = new Thickness(0, 16, 0, 8);
        form.Children.Add(characterHead);
        form.Children.Add(character);
        var chips = new ImagePromptAiChips(() => session.Ai, ai => session.Ai = ai) { Margin = new Thickness(0, 16, 0, 0) };
        form.Children.Add(chips);
        form.Children.Add(roundsRow);
        form.Children.Add(foot);
        var limits = Theme.T(Tr("사진, 사람, 실제 질감에는 맞지 않음", "Not suited to photos, people or real textures"), 11.5, Theme.P.TextFaint, Theme.Regular, false);
        limits.Margin = new Thickness(0, 14, 0, 0);
        form.Children.Add(limits);
        Grid.SetColumn(form, 1);
        form.VerticalAlignment = VerticalAlignment.Top;
        Children.Add(form);

        PaintZone();
        PaintCharacter();
        PaintRounds();
        PaintStart();
    }

    /// 시작 was pressed with a reference in.
    public event Action? StartRequested;

    public string? Reference { get; private set; }

    public string? Character { get; private set; }

    public string Example => example.Text.Trim();

    /// Takes the first picture of `files` as the reference; false when none is one.
    public bool SetReference(System.Collections.Generic.IEnumerable<string> files)
    {
        if (files.FirstOrDefault(PictureFiles.IsPicture) is not { } file) return false;
        Reference = file;
        PaintZone();
        PaintStart();
        return true;
    }

    private void SetCharacter(string file)
    {
        Character = file;
        PaintCharacter();
    }

    private void PickReference()
    {
        if (Pick(Tr("레퍼런스 그림", "Reference picture")) is { } file) SetReference(new[] { file });
    }

    private void PickCharacter()
    {
        if (Pick(Tr("캐릭터 그림", "Character picture")) is { } file) SetCharacter(file);
    }

    private string? Pick(string title)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Title = title, Filter = Tr("그림|*.png;*.jpg;*.jpeg;*.webp;*.gif;*.bmp;*.tif;*.tiff", "Pictures|*.png;*.jpg;*.jpeg;*.webp;*.gif;*.bmp;*.tif;*.tiff") };
        return dlg.ShowDialog(owner) == true ? dlg.FileName : null;
    }

    private void TakeDrop(DragEventArgs e, bool reference)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files) return;
        if (reference) SetReference(files);
        else if (files.FirstOrDefault(PictureFiles.IsPicture) is { } file) SetCharacter(file);
        e.Handled = true;
    }

    private static void Over(DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    /// The big area: the invitation to drop a picture, or the picture chosen with a way to change it.
    private void PaintZone()
    {
        var inner = new Grid();
        if (Reference is null)
        {
            inner.Children.Add(HomeViews.Dashes(Theme.P.Line));
            var col = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var icon = Theme.Glyph(PictureGlyph, 26, Theme.P.TextDim);
            icon.Margin = new Thickness(0, 0, 0, 14);
            col.Children.Add(icon);
            col.Children.Add(Centered(Tr("레퍼런스 그림 끌어다 놓기", "Drop a reference picture"), 13.5, Theme.P.Text, Theme.Semi));
            var how = Centered(Tr("붙여넣기 Ctrl+V, PNG JPG WebP 한 장", "Paste with Ctrl+V, one PNG, JPG or WebP"), 12, Theme.P.TextDim, Theme.Regular);
            how.Margin = new Thickness(0, 4, 0, 14);
            col.Children.Add(how);
            var choose = ActionButton.Make(Tr("파일 고르기", "Choose file"), false, PickReference);
            choose.Margin = new Thickness(0);
            choose.Height = 28;
            choose.HorizontalAlignment = HorizontalAlignment.Center;
            col.Children.Add(choose);
            inner.Children.Add(col);
        }
        else
        {
            var picture = new ReferencePicture(Reference) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 40) };
            inner.Children.Add(picture);
            var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom };
            bar.Children.Add(Theme.T(System.IO.Path.GetFileName(Reference), 12, Theme.P.TextDim, Theme.Regular));
            bar.Children.Add(new PromptGhostButton(G.Refresh, Tr("바꾸기", "Change"), PickReference) { Margin = new Thickness(8, 0, 0, 0) });
            inner.Children.Add(bar);
        }
        zone.Child = inner;
    }

    private void PaintCharacter()
    {
        var inner = new Grid();
        if (Character is null)
        {
            inner.Children.Add(HomeViews.Dashes(Theme.P.Line));
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(Theme.Glyph(G.Add, 11, Theme.P.TextDim));
            var text = Theme.T(Tr("L5 인물 자리에 넣기", "Put in the L5 figure slot"), 12, Theme.P.TextDim, Theme.Regular, false);
            text.Margin = new Thickness(8, 0, 0, 0);
            row.Children.Add(text);
            inner.Children.Add(row);
        }
        else
        {
            inner.Children.Add(new SmoothBorder { Role = () => Radii.Control(8, CharacterHeight), Background = Theme.P.Card });
            var row = new Grid { Margin = new Thickness(8, 0, 4, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var thumb = new ReferencePicture(Character) { Height = CharacterHeight - 16, VerticalAlignment = VerticalAlignment.Center };
            var name = Theme.T(System.IO.Path.GetFileName(Character), 12, Theme.P.Text, Theme.Regular);
            name.Margin = new Thickness(10, 0, 8, 0);
            Grid.SetColumn(name, 1);
            var remove = new PromptGhostButton(G.Close, Tr("빼기", "Remove"), () =>
            {
                Character = null;
                PaintCharacter();
            });
            Grid.SetColumn(remove, 2);
            row.Children.Add(thumb);
            row.Children.Add(name);
            row.Children.Add(remove);
            inner.Children.Add(row);
        }
        character.Child = inner;
    }

    private void PaintRounds()
    {
        rounds.Content = HomeViews.Stepper(session.Rounds, 1, (int)RoundsMax, n =>
        {
            session.Rounds = n;
            PaintRounds();
        }, (Tr($"반복 횟수 (1–{(int)RoundsMax})", $"Repeats (1–{(int)RoundsMax})"), Tr("횟수 줄이기", "Fewer repeats"), Tr("횟수 늘리기", "More repeats")));
    }

    /// 시작 is faint until a picture is in, and the line beside it says why.
    private void PaintStart()
    {
        bool ready = Reference is not null;
        start.Opacity = ready ? 1 : 0.45;
        start.Cursor = ready ? Cursors.Hand : Cursors.Arrow;
        reason.Text = ready ? "" : Tr("그림을 넣으면 시작할 수 있음", "Add a picture to start");
    }

    /// A field's name with the small 선택 tag beside it (both fields it heads are optional).
    private static FrameworkElement Heading(string text)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        row.Children.Add(Theme.T(text, 12, Theme.P.TextDim, Theme.Medium, false));
        row.Children.Add(new SmoothBorder
        {
            Role = () => Radii.Control(8, 18),
            Height = 18,
            Background = Theme.P.Card,
            Padding = new Thickness(7, 0, 7, 0),
            Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = Theme.Label(Tr("선택", "Optional"), 10.5, Theme.P.TextFaint, Theme.Regular, inBorder: true),
        });
        return row;
    }

    private static TextBlock Label(string text, Thickness margin, bool faint = false)
    {
        var t = Theme.T(text, 12, faint ? Theme.P.TextFaint : Theme.P.TextDim, Theme.Regular, false);
        t.Margin = margin;
        return t;
    }

    private static TextBlock Centered(string text, double size, Brush ink, FontWeight weight)
    {
        var t = Theme.T(text, size, ink, weight, false);
        t.HorizontalAlignment = HorizontalAlignment.Center;
        return t;
    }
}
