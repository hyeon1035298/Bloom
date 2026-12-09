using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Core;
using Bloom.Lab;

namespace Bloom.Ui;

/// Type QA's start panel (direction A's new-experiment layout): on the left the mode [글자 이미지 | 두 버전 | 폰트 파일] and
/// the place for its files; on the right the engine's fixed questions as it words them (each shown only when the
/// engine's conditions say it is asked), the glyph text that Windows OCR fills in first, the AI's model chips, 반복 횟수
/// for a hand-drawn picture, and 시작 with the reason it is not ready yet.
internal sealed class TypeQaStartPanel : Grid
{
    public const double SideWidth = 380;

    private const int OptionColumns = 2;

    /// The questions' loads by mode, kept for the whole run (Load).
    private static readonly Dictionary<string, Task<TypeQaQuestions>> Loads = new(StringComparer.Ordinal);

    private readonly Dictionary<string, TypeQaQuestions> questions = new();
    private readonly Dictionary<string, string> answers = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (Border well, TextBox box)> fields = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TypeQaSlot[]> slots = new();
    private readonly StackPanel side = new();
    private readonly Grid files = new();
    private readonly ContentControl startHost = new();
    private readonly Segmented modes;
    private readonly LabAiChips chips;
    private string mode = TypeQaMode.Glyphs;
    private string? ocrText; // what OCR last put in the text box: replaced again only while it is unedited
    private int rounds = LabRoundsRow.Default;

    /// 시작 with everything the run needs.
    public event Action<TypeQaStart>? Started;

    public TypeQaStartPanel(LabSession session)
    {
        chips = new LabAiChips(session) { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 2) };
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(TypeQaLook.Gap) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(SideWidth) });
        modes = new Segmented([(TypeQaMode.Glyphs, Tr("글자 이미지", "Glyph picture")), (TypeQaMode.Compare, Tr("두 버전", "Two versions")), (TypeQaMode.Font, Tr("폰트 파일", "Font file"))], mode)
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 14),
        };
        modes.Picked += m =>
        {
            mode = m;
            ShowFiles();
            _ = Refresh();
        };
        var left = new DockPanel();
        DockPanel.SetDock(modes, Dock.Top);
        left.Children.Add(modes);
        left.Children.Add(files);
        Children.Add(left);
        SetColumn(side, 2);
        Children.Add(side);
        ShowFiles();
        _ = Refresh();
    }

    /// Files dropped on the window or pasted: the first empty place that takes them (or the first place). True when taken.
    public bool Accept(IReadOnlyList<string> dropped)
    {
        var places = Places();
        bool taken = false;
        foreach (string f in dropped)
        {
            var slot = places.FirstOrDefault(s => s.File is null && s.Takes(f)) ?? places.FirstOrDefault(s => s.Takes(f) && !taken);
            if (slot is null) continue;
            slot.Set(f);
            taken = true;
        }
        return taken;
    }

    private TypeQaSlot[] Places()
    {
        if (slots.TryGetValue(mode, out var s)) return s;
        s = mode switch
        {
            TypeQaMode.Compare =>
            [
                new TypeQaSlot(Tr("앞 버전", "Earlier version"), Tr("앞 버전을 끌어다 놓으세요", "Drop the earlier version here"), false, null),
                new TypeQaSlot(Tr("뒤 버전", "Later version"), Tr("뒤 버전을 끌어다 놓으세요", "Drop the later version here"), false, null),
            ],
            TypeQaMode.Font => [new TypeQaSlot(Tr("폰트 파일", "Font file"), Tr("폰트 파일을 끌어다 놓으세요", "Drop a font file here"), true, null)],
            _ => [new TypeQaSlot(Tr("글자 이미지", "Glyph picture"), Tr("글자 이미지를 끌어다 놓으세요", "Drop a glyph picture here"), false, null)],
        };
        foreach (var slot in s)
        {
            var me = slot;
            slot.Changed += () =>
            {
                if (me == s[0] && me.File is { } f && TypeQaMode.Asks(mode)) _ = ReadText(me, f);
                _ = Refresh();
            };
        }
        return slots[mode] = s;
    }

    private void ShowFiles()
    {
        files.Children.Clear();
        files.ColumnDefinitions.Clear();
        var places = Places();
        for (int i = 0; i < places.Length; i++)
        {
            if (i > 0) files.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            files.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            SetColumn(places[i], i * 2);
            places[i].VerticalAlignment = VerticalAlignment.Top;
            files.Children.Add(places[i]);
        }
    }

    /// The right column again from the answers so far.
    private async Task Refresh()
    {
        string asked = mode;
        TypeQaQuestions? q = null;
        if (TypeQaMode.Asks(asked) && !questions.TryGetValue(asked, out q))
        {
            side.Children.Clear();
            side.Children.Add(TypeQaLook.Text(Tr("질문을 불러오는 중", "Loading questions"), TypeQaLook.Small, Theme.P.TextFaint));
            try
            {
                q = questions[asked] = await Load(asked);
            }
            catch (InvalidOperationException e)
            {
                Log.Error("type-qa questions", e);
                side.Children.Clear();
                side.Children.Add(TypeQaLook.Text(Tr("Type QA 엔진이 질문을 내지 못했습니다. 엔진을 다시 설치하세요.", "The Type QA engine returned no questions. Install the engine again."), TypeQaLook.Small, Theme.P.Danger));
                return;
            }
            if (asked != mode) return; // the mode changed while they loaded
        }
        side.Children.Clear();
        if (q is not null)
            foreach (var question in TypeQaArgs.Applying(q, answers))
                side.Children.Add(Question(question));
        side.Children.Add(chips);
        if (Corrects(q))
        {
            var row = new LabRoundsRow(rounds, Tr("AI가 글자를 옮기고 다시 재는 횟수", "How many times the AI moves glyphs and measures again"))
            {
                Margin = new Thickness(0, 12, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Left,
            };
            row.Changed += v => rounds = v;
            side.Children.Add(row);
        }
        side.Children.Add(startHost);
        ShowStart();
    }

    /// The engine's questions of `mode`, asked once for the whole Bloom run (its version is fixed by this build, so they
    /// never change): every panel and every Refresh waits on the same load; one that failed is asked again. UI thread only.
    private static Task<TypeQaQuestions> Load(string mode)
    {
        if (Loads.TryGetValue(mode, out var load) && !load.IsFaulted && !load.IsCanceled) return load;
        return Loads[mode] = TypeQaEngine.Questions(mode, default);
    }

    private void ShowStart()
    {
        questions.TryGetValue(mode, out var q);
        startHost.Content = StartRow(TypeQaMode.Asks(mode) ? q : null);
    }

    /// Whether 시작 runs correction rounds: a glyph picture whose made answer is one of the engine's hand-drawn kinds.
    private bool Corrects(TypeQaQuestions? q) =>
        mode == TypeQaMode.Glyphs && q is not null && answers.TryGetValue(TypeQaArgs.Made, out string? made) && q.Lettering.Contains(made, StringComparer.Ordinal);

    private FrameworkElement Question(TypeQaQuestion q)
    {
        var block = new StackPanel { Margin = new Thickness(0, 0, 0, 18) };
        var head = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var text = TypeQaLook.Text(q.Text, TypeQaLook.Small + 0.5, Theme.P.TextDim, Theme.Medium);
        head.Children.Add(text);
        block.Children.Add(head);
        switch (q.Kind)
        {
            case TypeQaQuestion.Choice:
                block.Children.Add(Choices(q));
                break;
            case TypeQaQuestion.Multi:
                foreach (var o in q.Options) block.Children.Add(Check(q, o));
                break;
            case TypeQaQuestion.Input when q.Id == TypeQaArgs.TextId:
                var ocr = Theme.T(Tr("OCR로 채움, 고칠 수 있음", "Filled by OCR, editable"), 11.5, Theme.P.TextFaint, Theme.Regular, false);
                ocr.Margin = new Thickness(12, 0, 0, 0);
                ocr.VerticalAlignment = VerticalAlignment.Top;
                SetColumn(ocr, 1);
                head.Children.Add(ocr);
                block.Children.Add(Field(q, Tr("한 줄에 글줄 하나", "One text line per line"), 3).well);
                break;
            case TypeQaQuestion.Input when q.Flag == "--body":
                block.Children.Add(BodyFile(q));
                break;
            case TypeQaQuestion.Input:
                block.Children.Add(Field(q, q.Note ?? "", 1).well);
                break;
        }
        return block;
    }

    private (Border well, TextBox box) Field(TypeQaQuestion q, string hint, int lines)
    {
        if (fields.TryGetValue(q.Id, out var f))
        {
            if (f.well.Parent is Panel p) p.Children.Remove(f.well);
            return f;
        }
        f = TypeQaLook.Field(answers.GetValueOrDefault(q.Id, ""), hint, lines);
        var box = f.box;
        box.TextChanged += (_, _) =>
        {
            answers[q.Id] = box.Text;
            ShowStart(); // a typed answer can let 시작 go
        };
        return fields[q.Id] = f;
    }

    private FrameworkElement Choices(TypeQaQuestion q)
    {
        var grid = new UniformGrid { Columns = Math.Min(OptionColumns, q.Options.Count) };
        answers.TryGetValue(q.Id, out string? picked);
        foreach (var o in q.Options)
        {
            bool on = o.Value == picked;
            var label = Theme.Label(o.Label, TypeQaLook.Small, on ? Theme.P.Text : Theme.P.TextFaint, Theme.Medium, inBorder: true);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            var item = new SmoothBorder
            {
                Child = label,
                Height = 26,
                Margin = new Thickness(1),
                CornerRadius = Radii.Control(6, 26),
                Background = on ? Theme.P.Edge : Brushes.Transparent,
                TopLine = on ? Theme.P.Hilite : null,
                Cursor = Cursors.Hand,
                ToolTip = o.Description,
            };
            string value = o.Value;
            item.MouseLeftButtonUp += (_, e) =>
            {
                answers[q.Id] = value;
                e.Handled = true;
                _ = Refresh();
            };
            grid.Children.Add(item);
        }
        return new SmoothBorder { Child = grid, Background = Theme.P.Card, CornerRadius = Radii.Control(8), Padding = new Thickness(2) };
    }

    private FrameworkElement Check(TypeQaQuestion q, TypeQaOption o)
    {
        var picked = TypeQaArgs.Picked(answers.GetValueOrDefault(q.Id));
        bool on = picked.Contains(o.Value);
        var mark = new SmoothBorder
        {
            Width = 16,
            Height = 16,
            CornerRadius = Radii.Control(4, 16),
            Background = on ? Theme.P.Accent : Brushes.Transparent,
            BorderBrush = on ? Theme.P.Accent : Theme.P.EdgeStrong,
            BorderThickness = new Thickness(1),
            Child = on ? Theme.Glyph(Search.G.Check, 10, Theme.P.AccentInk) : null,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 3), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = o.Description };
        row.Children.Add(mark);
        var label = Theme.T(o.Label, TypeQaLook.Body, Theme.P.Text, Theme.Regular, false);
        label.Margin = new Thickness(10, 0, 0, 0);
        row.Children.Add(label);
        string value = o.Value;
        row.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (!picked.Remove(value))
            {
                picked.Add(value);
                // a pair the engine says can't go together: the newly picked one wins
                foreach (var (a, b) in q.Exclusive)
                    if (a == value) picked.Remove(b);
                    else if (b == value) picked.Remove(a);
            }
            answers[q.Id] = string.Join(TypeQaArgs.Separator, q.Options.Select(x => x.Value).Where(picked.Contains));
            _ = Refresh();
        };
        return row;
    }

    private FrameworkElement BodyFile(TypeQaQuestion q)
    {
        var slot = new TypeQaSlot(q.Text, Tr("장식을 끈 버전을 끌어다 놓으세요", "Drop the version without decoration here"), false, answers.GetValueOrDefault(q.Id));
        slot.Changed += () =>
        {
            if (slot.File is { } f) answers[q.Id] = f;
            else answers.Remove(q.Id);
            _ = Refresh();
        };
        return slot;
    }

    private FrameworkElement StartRow(TypeQaQuestions? q)
    {
        var row = new Grid { Margin = new Thickness(0, 14, 0, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        string? why = Why(q);
        var reason = TypeQaLook.Text(why ?? "", TypeQaLook.Small, Theme.P.TextFaint);
        reason.VerticalAlignment = VerticalAlignment.Center;
        reason.Margin = new Thickness(0, 0, 12, 0);
        row.Children.Add(reason);
        var start = TypeQaLook.Primary(Tr("시작", "Start"), Start);
        start.IsEnabled = why is null;
        SetColumn(start, 1);
        row.Children.Add(start);
        return row;
    }

    /// Why 시작 can't run yet, or null.
    private string? Why(TypeQaQuestions? q)
    {
        if (Places().Any(s => s.File is null))
            return mode switch
            {
                TypeQaMode.Compare => Tr("시작하려면 두 버전을 넣으세요", "Add both versions to start"),
                TypeQaMode.Font => Tr("시작하려면 폰트 파일을 넣으세요", "Add a font file to start"),
                _ => Tr("시작하려면 이미지를 넣으세요", "Add a picture to start"),
            };
        if (!TypeQaMode.Asks(mode)) return null;
        if (q is null) return Tr("질문을 불러오는 중", "Loading questions");
        return TypeQaArgs.Missing(q, answers) is { } text ? Tr("답할 질문 ", "Questions to answer ") + text : null;
    }

    private void Start()
    {
        questions.TryGetValue(mode, out var q);
        if (Why(q) is not null) return;
        var given = new Dictionary<string, string>(StringComparer.Ordinal);
        if (q is not null)
            foreach (var question in TypeQaArgs.Applying(q, answers))
                if (answers.TryGetValue(question.Id, out string? a)) given[question.Id] = question.Id == TypeQaArgs.TextId ? "" : a.Trim();
        string text = TypeQaMode.Asks(mode) ? answers.GetValueOrDefault(TypeQaArgs.TextId, "") : "";
        Started?.Invoke(new TypeQaStart(mode, Places().Select(s => s.File!).ToList(), given, text, Corrects(q) ? rounds : 0));
    }

    /// Windows OCR's reading of the picture, one line per text line, in the text box while it is empty or still OCR's and
    /// the picture is still the one in `slot` (a reading of one replaced meanwhile is dropped).
    private async Task ReadText(TypeQaSlot slot, string file)
    {
        string current = answers.GetValueOrDefault(TypeQaArgs.TextId, "");
        if (current.Length > 0 && current != ocrText) return; // the user's own text stays
        var pixels = await Task.Run(() => Bgra(file));
        if (pixels is not { } p) return;
        var read = await Bloom.Ocr.WinOcr.Recognize(p.px, p.w, p.h, null);
        if (read is null || read.Text.Trim().Length == 0 || slot.File != file) return;
        string lines = string.Join("\n", read.Text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0));
        if (answers.GetValueOrDefault(TypeQaArgs.TextId, "") is var now && now.Length > 0 && now != ocrText) return; // typed in meanwhile
        ocrText = lines;
        answers[TypeQaArgs.TextId] = lines;
        if (fields.TryGetValue(TypeQaArgs.TextId, out var f)) f.box.Text = lines;
        await Refresh();
    }

    private static (byte[] px, int w, int h)? Bgra(string file)
    {
        try
        {
            using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var frame = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
            int w = frame.PixelWidth, h = frame.PixelHeight;
            var px = new byte[w * h * 4];
            new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0).CopyPixels(px, w * 4, 0);
            return (px, w, h);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException or ArgumentException or InvalidOperationException or OverflowException)
        {
            Log.Error("type-qa ocr", e);
            return null;
        }
    }
}
