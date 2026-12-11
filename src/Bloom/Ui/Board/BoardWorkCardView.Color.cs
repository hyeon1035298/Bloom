using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Bloom.Board.Core;
using Bloom.Board.Design;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui.Board;

/// The colour token card's inspector: the seed (HEX and OKLCH L / C / H, written to the card as they move), the
/// 50–950 scale made from it, the contrast of its pairs by APCA or WCAG with the smallest lightness move that fixes a
/// failing one, and the scale exported as CSS, Tailwind, DTCG, ASE, GPL or SVG.
internal sealed partial class BoardWorkCardView
{
    private const string ApcaKey = "apca", WcagKey = "wcag";
    private const string CssKey = "css", TailwindKey = "tailwind", DtcgKey = "dtcg", AseKey = "ase", GplKey = "gpl", SvgKey = "svg";

    /// The exported tokens' name ("--brand-500") and their group's.
    private const string ExportPrefix = "brand", ExportGroup = "Brand";

    /// The sliders' steps: lightness and chroma in hundredths, hue in degrees.
    private const int LightnessSteps = 100, ChromaSteps = 40, HueSteps = 360;

    /// Under this chroma a colour is a gray and its hue means nothing: the hue slider stays where it was.
    private const double GrayChroma = 0.005;

    /// The pairs of the scale every token card is checked with (text step, ground step).
    private static readonly (int fg, int bg)[] CheckedPairs = [(100, 700), (50, 800), (950, 100), (500, 50)];

    private string contrastMode = ApcaKey;
    private string exportFormat = CssKey;
    private int? pickedStep;
    private string? fixNote;

    /// A text colour on a ground, one line of the contrast check.
    private readonly record struct ContrastPair(string Label, Color Fg, Color Bg, bool Selected);

    /// The token's seed: its own, else its palette's first colour, else Bloom's accent.
    private static Color SeedOf(BoardColorToken token)
    {
        if (ColorBook.Parse(token.SeedHex ?? "") is { } seed) return Color.FromRgb(seed.R, seed.G, seed.B);
        foreach (string hex in token.PaletteHex ?? [])
            if (ColorBook.Parse(hex ?? "") is { } first) return Color.FromRgb(first.R, first.G, first.B);
        Color accent = Theme.P.Accent.Color;
        return Color.FromRgb(accent.R, accent.G, accent.B);
    }

    private static bool Same(Color a, Color b) => a.R == b.R && a.G == b.G && a.B == b.B;

    private static int ToStep(double value, int max) => Math.Clamp((int)Math.Round(value), 0, max);

    private static string OklchLabel(Color color)
    {
        var (l, c, h) = Oklch.From(color);
        return string.Create(CultureInfo.InvariantCulture, $"oklch({l:0.00} {c:0.00} {h:0})");
    }

    private void BuildColor(BoardItem item)
    {
        string id = item.Id;
        var token = item.ColorToken ?? new BoardColorToken();
        Color seed = SeedOf(token);
        bool syncing = false;
        string? gesture = null; // one undo step for a drag of a slider or a visit to the HEX box

        var info = Theme.T("", 11, Theme.P.TextDim, Theme.Regular, false);
        info.FontFamily = Theme.Mono;
        var head = BoardDockPanel.Section(Tr("시드", "Seed"));
        Grid.SetColumn(info, 1);
        head.Children.Add(info);
        Add(head);

        var chip = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        var hexBox = BoardDockPanel.TextInput(ColorBook.Hex(seed), false, mono: true);
        hexBox.MaxLength = 9;
        hexBox.Width = 76;
        hexBox.CharacterCasing = CharacterCasing.Upper;
        AutomationProperties.SetName(hexBox, Tr("시드 HEX", "Seed HEX"));
        var hexRow = new StackPanel { Orientation = Orientation.Horizontal };
        hexRow.Children.Add(chip);
        hexRow.Children.Add(BoardDockPanel.Well(hexBox));
        Add(Labeled("HEX", hexRow));

        var (l0, c0, h0) = Oklch.From(seed);
        var lightness = new LevelSlider(ToStep(l0 * LightnessSteps, LightnessSteps), 0, LightnessSteps, v => (v / 100.0).ToString("0.00", CultureInfo.InvariantCulture));
        var chroma = new LevelSlider(ToStep(c0 * 100, ChromaSteps), 0, ChromaSteps, v => (v / 100.0).ToString("0.00", CultureInfo.InvariantCulture));
        var hue = new LevelSlider(ToStep(h0, HueSteps), 0, HueSteps, v => v.ToString(CultureInfo.InvariantCulture) + "°");
        Add(Labeled(Tr("L 명도", "L lightness"), lightness));
        Add(Labeled(Tr("C 채도", "C chroma"), chroma));
        Add(Labeled(Tr("H 색상", "H hue"), hue));

        var live = new StackPanel();
        Add(live);

        void Fill()
        {
            live.Children.Clear();
            var scale = TonalScale.FromSeed(seed);
            info.Text = ColorBook.Hex(seed) + " · " + OklchLabel(seed);
            chip.Background = BoardDockPanel.Frozen(seed);
            FillScale(live, scale, Fill);
            FillContrast(live, id, token, scale, Fill);
            FillExport(live, scale, Fill);
        }

        void SyncSliders()
        {
            var (l, c, h) = Oklch.From(seed);
            lightness.Step(ToStep(l * LightnessSteps, LightnessSteps) - lightness.Value);
            chroma.Step(ToStep(c * 100, ChromaSteps) - chroma.Value);
            if (c >= GrayChroma) hue.Step(ToStep(h, HueSteps) - hue.Value);
        }

        // The seed set from a control. That control keeps what it shows (the sliders their steps, the box what was
        // typed): read back from the colour they would jump, as sRGB cannot show every L / C / H.
        void SetSeed(Color color, bool fromHexBox, bool fromSliders)
        {
            Color next = Color.FromRgb(color.R, color.G, color.B);
            if (Same(next, seed)) return;
            seed = next;
            string hex = ColorBook.Hex(seed);
            syncing = true;
            if (!fromHexBox) hexBox.Text = hex;
            if (!fromSliders) SyncSliders();
            syncing = false;
            gesture ??= BoardOpFactory.NewBatchId();
            // a seed set by hand makes the card that seed's scale, whatever it was made from: the palette (what the
            // guests' viewer and the MCP read) goes with it
            List<string> palette = [.. TonalScale.FromSeed(seed).Stops.Select(s => ColorBook.Hex(s.Color))];
            ApplyLive(id,
            [
                Ops.SetField(id, "colorToken.seedHex", hex, gesture),
                Ops.SetField(id, "colorToken.paletteHex", palette, gesture),
                Ops.SetField(id, "colorToken.sourceMode", ColorSourceMode.Seed, gesture),
            ]);
        }

        void FromSliders() => SetSeed(Oklch.To(lightness.Value / 100.0, chroma.Value / 100.0, hue.Value), fromHexBox: false, fromSliders: true);

        foreach (var slider in new[] { lightness, chroma, hue })
        {
            slider.Moved += _ => FromSliders();
            slider.Picked += _ =>
            {
                FromSliders();
                gesture = null;
            };
        }

        void CommitHex()
        {
            string text = hexBox.Text.Trim();
            if (text.Length > 0 && !text.StartsWith('#') && text.All(Uri.IsHexDigit)) text = "#" + text;
            if (ColorBook.Parse(text) is { } typed) SetSeed(typed, fromHexBox: true, fromSliders: false);
            else Flash(Tr("HEX 값을 확인하세요. #E05A8A 형식으로 입력합니다.", "Check the HEX value. Example: #E05A8A"), true);
            syncing = true;
            hexBox.Text = ColorBook.Hex(seed);
            syncing = false;
            gesture = null;
        }

        hexBox.TextChanged += (_, _) =>
        {
            if (syncing) return;
            string text = hexBox.Text.Trim();
            // while typing only a whole six-digit code is taken: "#E05" on the way to "#E05A8A" is a colour too
            if (text.Length == 7 && text.StartsWith('#') && ColorBook.Parse(text) is { } typed) SetSeed(typed, fromHexBox: true, fromSliders: false);
        };
        hexBox.LostKeyboardFocus += (_, _) => CommitHex();
        hexBox.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            CommitHex();
            e.Handled = true;
        };

        refreshLive = () =>
        {
            if (state.FindLiveItem(id)?.ColorToken is not { } now) return;
            token = now;
            Color current = SeedOf(now);
            if (!Same(current, seed))
            {
                seed = current;
                syncing = true;
                if (!hexBox.IsKeyboardFocusWithin) hexBox.Text = ColorBook.Hex(seed);
                SyncSliders();
                syncing = false;
            }
            Fill();
        };
        Fill();
    }

    // ── the 50–950 scale ────────────────────────────────────────────────────────────────────────

    private void FillScale(StackPanel into, TonalScale scale, Action refill)
    {
        int count = scale.Stops.Count;
        int first = scale.Stops[0].Step, last = scale.Stops[count - 1].Step;
        into.Children.Add(BoardDockPanel.Section(Tr($"OKLCH 단계 {first}–{last}", $"OKLCH steps {first}–{last}"), Tr($"{count}단계", $"{count} steps")));

        int picked = pickedStep is { } wanted && scale.Stops.Any(s => s.Step == wanted) ? wanted : scale.SeedStep;
        var strip = new UniformGrid { Rows = 1, Height = 30 };
        var labels = new UniformGrid { Rows = 1, Margin = new Thickness(0, 5, 0, 0) };
        for (int i = 0; i < count; i++)
        {
            var stop = scale.Stops[i];
            int step = stop.Step;
            bool on = step == picked;
            var ink = BoardDockPanel.Frozen(BoardDockPanel.InkOn(stop.Color));
            string hex = ColorBook.Hex(stop.Color);
            double left = i == 0 ? 6 : 0, right = i == count - 1 ? 6 : 0;
            var cell = new Border
            {
                Background = BoardDockPanel.Frozen(stop.Color),
                CornerRadius = new CornerRadius(left, right, right, left),
                BorderThickness = new Thickness(on ? 2 : 0),
                BorderBrush = on ? ink : null,
                Cursor = Cursors.Hand,
                ToolTip = $"{step} · {hex} · {OklchLabel(stop.Color)}",
            };
            // the dot marks the step the seed itself sits on
            if (step == scale.SeedStep)
                cell.Child = new Ellipse { Width = 5, Height = 5, Fill = ink, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 4) };
            AutomationProperties.SetName(cell, Tr($"{step} 단계 {hex}", $"Step {step} {hex}"));
            cell.MouseLeftButtonUp += (_, e) =>
            {
                pickedStep = step;
                refill();
                e.Handled = true;
            };
            strip.Children.Add(cell);

            var label = Theme.T(step.ToString(CultureInfo.InvariantCulture), 9.5, on ? Theme.P.Text : Theme.P.TextFaint, on ? Theme.Semi : Theme.Regular, false);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            labels.Children.Add(label);
        }
        into.Children.Add(strip);
        into.Children.Add(labels);

        Color color = scale[picked];
        string pickedHex = ColorBook.Hex(color);
        var swatch = new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(3), Background = BoardDockPanel.Frozen(color), Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
        var name = Theme.T(picked.ToString(CultureInfo.InvariantCulture), 12, Theme.P.Text, Theme.Semi, false);
        name.Margin = new Thickness(0, 0, 8, 0);
        var code = Theme.T(pickedHex, 11, Theme.P.Text, Theme.Regular, false);
        code.FontFamily = Theme.Mono;
        var oklch = Theme.T(OklchLabel(color), 11, Theme.P.TextDim, Theme.Regular);
        oklch.FontFamily = Theme.Mono;
        oklch.HorizontalAlignment = HorizontalAlignment.Right;
        oklch.Margin = new Thickness(8, 0, 4, 0);
        var copy = BoardDockPanel.IconButton(G.Copy, Tr($"{pickedHex} 복사", $"Copy {pickedHex}"), () => CopyText(pickedHex, Tr($"{picked} {pickedHex} 복사 완료", $"{picked} {pickedHex} copied")), size: 24, glyphSize: 11);

        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var cells = new UIElement[] { swatch, name, code, oklch, copy };
        for (int i = 0; i < cells.Length; i++)
        {
            Grid.SetColumn(cells[i], i);
            row.Children.Add(cells[i]);
        }
        into.Children.Add(new SmoothBorder
        {
            Child = row,
            Background = Theme.P.Well,
            CornerRadius = Radii.Control(8),
            Padding = new Thickness(10, 3, 4, 3),
            Margin = new Thickness(0, 8, 0, 0),
        });
    }

    // ── contrast ────────────────────────────────────────────────────────────────────────────────

    /// The scale's checked pairs, and before them the card's own pair when it is none of those.
    private static List<ContrastPair> ContrastRows(BoardColorToken token, TonalScale scale)
    {
        Color? ownFg = token.SelectedPair is { } own ? ColorBook.Parse(own.FgHex ?? "") : null;
        Color? ownBg = token.SelectedPair is { } pair ? ColorBook.Parse(pair.BgHex ?? "") : null;
        var rows = new List<ContrastPair>();
        bool matched = false;
        foreach (var (fgStep, bgStep) in CheckedPairs)
        {
            Color fg = scale[fgStep], bg = scale[bgStep];
            bool on = ownFg is { } f && ownBg is { } b && Same(f, fg) && Same(b, bg);
            matched |= on;
            rows.Add(new ContrastPair($"{fgStep} / {bgStep}", fg, bg, on));
        }
        if (!matched && ownFg is { } customFg && ownBg is { } customBg)
            rows.Insert(0, new ContrastPair(Tr("선택한 쌍", "Selected pair"), Color.FromRgb(customFg.R, customFg.G, customFg.B), Color.FromRgb(customBg.R, customBg.G, customBg.B), true));
        return rows;
    }

    private static double ApcaOf(ContrastPair pair) => Math.Abs(ApcaContrast.ComputeLc(pair.Fg, pair.Bg));

    private static double WcagOf(ContrastPair pair) => ColorBook.Contrast(pair.Fg, pair.Bg);

    /// AAA, AA or 미달 by the standard chosen: WCAG 7:1 and 4.5:1, APCA Lc 90 (body text) and Lc 75 (text).
    private (string label, bool pass) GradeOf(ContrastPair pair)
    {
        bool apca = contrastMode == ApcaKey;
        double lc = ApcaOf(pair), ratio = WcagOf(pair);
        if (apca ? lc >= ApcaContrast.BodyMin : ratio >= ContrastGrade.Aaa) return ("AAA", true);
        if (apca ? lc >= ApcaContrast.NormalMin : ratio >= ContrastGrade.Aa) return ("AA", true);
        return (Tr("미달", "Fail"), false);
    }

    private void FillContrast(StackPanel into, string id, BoardColorToken token, TonalScale scale, Action refill)
    {
        var head = BoardDockPanel.Section(Tr("대비 검사", "Contrast check"));
        head.Margin = new Thickness(0, 16, 0, 6);
        var mode = new Segmented(new (string value, string label)[] { (ApcaKey, "APCA"), (WcagKey, "WCAG") }, contrastMode);
        mode.Picked += key =>
        {
            contrastMode = key;
            fixNote = null;
            refill();
        };
        Grid.SetColumn(mode, 1);
        head.Children.Add(mode);
        into.Children.Add(head);

        var rows = ContrastRows(token, scale);
        foreach (var row in rows) into.Children.Add(ContrastLine(id, row));

        // the pair 최소 이동 보정 works on: the chosen one, else the first that fails
        int at = rows.FindIndex(r => r.Selected);
        if (at < 0) at = rows.FindIndex(r => !GradeOf(r).pass);
        var fix = BoardDockPanel.TextButton(Tr("최소 이동 보정", "Smallest fix"), () =>
        {
            if (at >= 0) FixPair(id, rows[at]);
        }, G.Sliders);
        fix.ToolTip = Tr("색상은 그대로 두고 명도만 가장 조금 옮겨 기준을 맞춥니다.", "Keeps the hue and moves the lightness as little as it takes to meet the target.");
        BoardDockPanel.SetEnabled(fix, at >= 0 && !GradeOf(rows[Math.Max(at, 0)]).pass);
        string note = fixNote ?? (at < 0
            ? Tr("모든 쌍이 기준을 충족합니다.", "Every pair meets the target.")
            : GradeOf(rows[at]).pass ? Tr("선택한 쌍이 기준을 충족합니다.", "The selected pair meets the target.") : Tr($"{rows[at].Label} 보정", $"Fixes {rows[at].Label}"));
        var words = BoardDockPanel.Wrapped(note, 11.5, Theme.P.TextDim, keepWords: fixNote is null);
        words.Margin = new Thickness(10, 0, 0, 0);
        words.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetLiveSetting(words, AutomationLiveSetting.Polite);
        var line = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.Children.Add(fix);
        Grid.SetColumn(words, 1);
        line.Children.Add(words);
        into.Children.Add(line);
    }

    private SmoothBorder ContrastLine(string id, ContrastPair pair)
    {
        bool apca = contrastMode == ApcaKey;
        var (grade, pass) = GradeOf(pair);
        string lc = "Lc " + Math.Round(ApcaOf(pair)).ToString("0", CultureInfo.InvariantCulture);
        string ratio = WcagOf(pair).ToString("0.0", CultureInfo.InvariantCulture) + ":1";

        var sample = new Border
        {
            Width = 40,
            Height = 20,
            CornerRadius = new CornerRadius(5),
            Background = BoardDockPanel.Frozen(pair.Bg),
            BorderBrush = Theme.P.Edge,
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = new TextBlock
            {
                Text = "가Aa",
                FontFamily = Theme.Sans,
                FontSize = 10.5,
                FontWeight = Theme.Semi,
                Foreground = BoardDockPanel.Frozen(pair.Fg),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        var label = Theme.T(pair.Label, 11, Theme.P.Text, Theme.Regular);
        label.FontFamily = Theme.Mono;
        var lcText = Theme.T(lc, 11, apca ? Theme.P.Text : Theme.P.TextFaint, apca ? Theme.Medium : Theme.Regular, false);
        lcText.FontFamily = Theme.Mono;
        var ratioText = Theme.T(ratio, 11, apca ? Theme.P.TextFaint : Theme.P.Text, apca ? Theme.Regular : Theme.Medium, false);
        ratioText.FontFamily = Theme.Mono;
        var dot = new Ellipse { Width = 6, Height = 6, Fill = BoardDockPanel.Frozen(pass ? colors.Ok : colors.Warn), Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center };
        var gradeText = Theme.T(grade, 11, Theme.P.Text, Theme.Medium, false);
        var verdict = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        verdict.Children.Add(dot);
        verdict.Children.Add(gradeText);

        var row = new Grid();
        foreach (double width in new[] { 46.0, double.NaN, 42, 50, 46 })
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = double.IsNaN(width) ? new GridLength(1, GridUnitType.Star) : new GridLength(width) });
        var cells = new UIElement[] { sample, label, lcText, ratioText, verdict };
        for (int i = 0; i < cells.Length; i++)
        {
            Grid.SetColumn(cells[i], i);
            row.Children.Add(cells[i]);
        }

        var line = new SmoothBorder
        {
            Child = row,
            Padding = new Thickness(5, 4, 6, 4),
            CornerRadius = Radii.Row(6),
            Background = pair.Selected ? Theme.P.Selected : Brushes.Transparent,
            Cursor = Cursors.Hand,
            ToolTip = $"{ColorBook.Hex(pair.Fg)} / {ColorBook.Hex(pair.Bg)}",
        };
        AutomationProperties.SetName(line, $"{pair.Label}, {lc}, {ratio}, {grade}");
        AutomationProperties.SetItemStatus(line, pair.Selected ? Tr("선택됨", "Selected") : "");
        if (!pair.Selected)
        {
            line.MouseEnter += (_, _) => line.Background = Theme.P.Hover;
            line.MouseLeave += (_, _) => line.Background = Brushes.Transparent;
        }
        line.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (pair.Selected) return;
            fixNote = null;
            ApplyLive(id, [Ops.SetField(id, "colorToken.selectedPair", PairOf(pair.Fg, pair.Bg), BoardOpFactory.NewBatchId())]);
        };
        return line;
    }

    private static BoardColorPair PairOf(Color fg, Color bg) => new() { FgHex = ColorBook.Hex(fg), BgHex = ColorBook.Hex(bg) };

    /// 최소 이동 보정: the pair's text or ground moved in lightness alone, whichever takes the smaller move, until the
    /// chosen standard's text grade is met (APCA Lc 75, WCAG 4.5:1). The fixed pair becomes the card's checked pair.
    private void FixPair(string id, ContrastPair pair)
    {
        bool apca = contrastMode == ApcaKey;
        var result = apca
            ? ContrastFixer.FixForApca(pair.Fg, pair.Bg, ApcaContrast.NormalMin)
            : ContrastFixer.FixForWcag(pair.Fg, pair.Bg, ContrastGrade.Aa);
        if (result.AlreadySatisfied)
        {
            fixNote = Tr("이미 기준을 충족합니다.", "Already meets the target.");
            refreshLive?.Invoke();
            return;
        }
        ContrastCandidate? best = result.AdjustForeground;
        if (result.AdjustBackground is { } ground && (best is not { } text || ground.OkLabDistance < text.OkLabDistance)) best = ground;
        if (best is not { } fix)
        {
            fixNote = Tr("명도만으로는 기준을 맞출 수 없습니다. 다른 쌍 선택이 필요합니다.", "Lightness alone cannot reach the target. Please pick another pair.");
            refreshLive?.Invoke();
            return;
        }
        bool movedText = !Same(fix.Foreground, pair.Fg);
        string side = movedText ? Tr("글자색", "Text") : Tr("배경색", "Ground");
        string hex = ColorBook.Hex(movedText ? fix.Foreground : fix.Background);
        string delta = fix.DeltaL.ToString("+0.00;-0.00", CultureInfo.InvariantCulture);
        fixNote = Tr($"{side} 명도 {delta} → {hex}, 색상 그대로", $"{side} lightness {delta} → {hex}, hue kept")
            + (fix.UsedFallback ? Tr(" (채도 낮춤)", " (chroma lowered)") : "");
        ApplyLive(id, [Ops.SetField(id, "colorToken.selectedPair", PairOf(fix.Foreground, fix.Background), BoardOpFactory.NewBatchId())]);
    }

    // ── export ──────────────────────────────────────────────────────────────────────────────────

    private void FillExport(StackPanel into, TonalScale scale, Action refill)
    {
        into.Children.Add(BoardDockPanel.Section(Tr("내보내기", "Export")));
        var formats = new WrapPanel();
        foreach (var (key, label) in new[] { (CssKey, "CSS"), (TailwindKey, "Tailwind"), (DtcgKey, "DTCG"), (AseKey, "ASE"), (GplKey, "GPL"), (SvgKey, "SVG") })
        {
            string picked = key;
            var tab = BoardDockPanel.ToggleChip(label, exportFormat == key, () =>
            {
                exportFormat = picked;
                refill();
            });
            tab.Padding = new Thickness(7, 0, 7, 0);
            tab.Margin = new Thickness(0, 0, 4, 6);
            formats.Children.Add(tab);
        }
        into.Children.Add(formats);

        // ASE is a binary file: there is nothing to read or copy, only to save
        byte[]? bytes = exportFormat == AseKey ? SwatchExport.ToAseBytes(scale, ExportGroup) : null;
        int size = bytes?.Length ?? 0;
        string text = exportFormat switch
        {
            TailwindKey => SwatchExport.ToTailwindV4Theme(scale, ExportPrefix),
            DtcgKey => SwatchExport.ToDtcgJson(scale, ExportPrefix),
            GplKey => SwatchExport.ToGplText(scale, ExportGroup),
            SvgKey => SwatchExport.ToSvgChips(scale, ExportPrefix),
            AseKey => Tr(
                $"Adobe 스와치 파일(.ase), {size:N0}바이트\n색 {scale.Stops.Count}개가 ‘{ExportGroup}’ 그룹에 담깁니다.\n파일로 내보낸 뒤 Photoshop이나 Illustrator의 스와치 패널에서 불러옵니다.",
                $"Adobe swatch file (.ase), {size:N0} bytes\n{scale.Stops.Count} colors in the group ‘{ExportGroup}’.\nExport it to a file, then load it from the Swatches panel of Photoshop or Illustrator."),
            _ => SwatchExport.ToCssVariables(scale, ExportPrefix),
        };

        var preview = BoardDockPanel.TextInput(text.Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd('\n'), true, mono: bytes is null);
        preview.IsReadOnly = true;
        preview.FontSize = 11;
        preview.Foreground = Theme.P.TextDim;
        preview.TextWrapping = bytes is null ? TextWrapping.NoWrap : TextWrapping.Wrap;
        preview.MaxHeight = 190;
        preview.VerticalAlignment = VerticalAlignment.Top;
        AutomationProperties.SetName(preview, Tr("내보내기 미리보기", "Export preview"));
        into.Children.Add(new SmoothBorder
        {
            Child = preview,
            Background = Theme.P.Code,
            CornerRadius = Radii.Card(8),
            Padding = new Thickness(10, 8, 10, 9),
        });

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        if (bytes is null)
        {
            var copy = BoardDockPanel.TextButton(Tr("복사", "Copy"), () => CopyText(text, Tr("내보내기 코드 복사 완료", "Export code copied")), G.Copy);
            copy.Margin = new Thickness(0, 0, 6, 0);
            buttons.Children.Add(copy);
        }
        buttons.Children.Add(BoardDockPanel.TextButton(Tr("파일로 내보내기", "Export to file"), () => SaveExport(text, bytes), G.Download));
        into.Children.Add(buttons);
    }

    private void SaveExport(string text, byte[]? bytes)
    {
        var (extension, kind) = exportFormat switch
        {
            TailwindKey => ("css", "Tailwind CSS"),
            DtcgKey => ("json", "Design Tokens JSON"),
            AseKey => ("ase", "Adobe Swatch Exchange"),
            GplKey => ("gpl", "GIMP Palette"),
            SvgKey => ("svg", "SVG"),
            _ => ("css", "CSS"),
        };
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            FileName = ExportPrefix + "-scale",
            DefaultExt = "." + extension,
            AddExtension = true,
            OverwritePrompt = true,
            Filter = $"{kind} (*.{extension})|*.{extension}",
        };
        bool? picked = Window.GetWindow(this) is { } owner ? dialog.ShowDialog(owner) : dialog.ShowDialog();
        if (picked != true) return;
        try
        {
            if (bytes is not null) File.WriteAllBytes(dialog.FileName, bytes);
            else File.WriteAllText(dialog.FileName, text, new UTF8Encoding(false));
            string name = System.IO.Path.GetFileName(dialog.FileName);
            Flash(Tr($"‘{name}’ 저장 완료", $"Saved ‘{name}’"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException)
        {
            Log.Error("board swatch export", e);
            Flash(Tr("파일을 저장하지 못했습니다. 다른 위치 선택이 필요합니다.", "Could not save the file. Please choose another location."), true);
        }
    }
}
