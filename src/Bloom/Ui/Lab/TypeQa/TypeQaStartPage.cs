using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Bloom.Core;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// Type QA before its start: on the canvas the place for a glyph picture, two versions of one or a font file, and in the
/// right column which of the three, the engine's fixed questions as it words them (each only when its conditions say it
/// is asked), the AI, how often it moves letters for a hand-drawn picture, and 시작 with what is still missing.
internal sealed class TypeQaStartPage
{
    private const char FontGlyph = '\uE8D2';

    private readonly LabSession session;
    private readonly ILabHost host;
    private readonly StudioProps page;
    private readonly TypeQaAnswers answers;
    private readonly Segmented ways;
    private readonly Dictionary<string, string?[]> files = new(StringComparer.Ordinal);
    private TypeQaQuestions? questions;
    private int rounds = LabRounds.Default;

    /// 시작 with everything the run needs.
    public event Action<TypeQaStart>? Started;

    /// A file was put in or another way in was picked: the canvas follows.
    public event Action? FilesChanged;

    public TypeQaStartPage(LabSession session, ILabHost host, StudioProps page, TypeQaQuestions? supplied = null)
    {
        this.session = session;
        this.host = host;
        this.page = page;
        questions = supplied;
        answers = new TypeQaAnswers(host);
        answers.Picked += () => _ = Paint();
        answers.Typed += Foot;
        ways = new Segmented([(TypeQaMode.Glyphs, Tr("이미지", "Picture")), (TypeQaMode.Compare, Tr("두 버전", "Two versions")), (TypeQaMode.Font, Tr("폰트", "Font"))], Mode) { HorizontalAlignment = HorizontalAlignment.Left };
        ways.TakeKeyboard(arrows: true);
        ways.Picked += m =>
        {
            if (m == Mode) return;
            Mode = m;
            FilesChanged?.Invoke();
            _ = Paint();
        };
        _ = Paint();
    }

    public string Mode { get; private set; } = TypeQaMode.Glyphs;

    /// The files put in, in the mode's order.
    public IReadOnlyList<string> Files => Slots.OfType<string>().ToList();

    private string?[] Slots => files.TryGetValue(Mode, out var s) ? s : files[Mode] = new string?[TypeQaMode.Files(Mode)];

    private bool Takes(string file) => Mode == TypeQaMode.Font ? TypeQaFonts.IsFontName(file) && File.Exists(file) : PictureFiles.IsPicture(file);

    private bool Fits(IReadOnlyList<string> dropped) => dropped.Any(Takes);

    /// Files dropped or pasted: each to the first empty place, one more to the first place. A font file switches to the
    /// font's way in, a picture back to a glyph picture's. False when none is taken.
    public bool Accept(IReadOnlyList<string> dropped)
    {
        if (!dropped.Any(Takes))
        {
            if (Mode != TypeQaMode.Font && dropped.Any(f => TypeQaFonts.IsFontName(f) && File.Exists(f))) Mode = TypeQaMode.Font;
            else if (Mode == TypeQaMode.Font && dropped.Any(PictureFiles.IsPicture)) Mode = TypeQaMode.Glyphs;
            else return false;
        }
        bool first = true;
        foreach (string f in dropped.Where(Takes))
        {
            int at = Array.IndexOf(Slots, null);
            if (at < 0 && !first) break;
            Put(Math.Max(0, at), f);
            first = false;
        }
        FilesChanged?.Invoke();
        _ = Paint();
        return true;
    }

    private void Put(int slot, string file)
    {
        var slots = Slots;
        slots[slot] = file;
        if (slot == 0 && TypeQaMode.Asks(Mode)) answers.ReadText(file, () => ReferenceEquals(slots, Slots) && slots[0] == file);
    }

    private void Pick(int slot)
    {
        string fonts = string.Join(";", TypeQaFonts.Types.Select(t => "*" + t));
        string filter = Mode == TypeQaMode.Font ? Tr("폰트 파일", "Font files") + $" ({fonts})|{fonts}" : PictureFiles.Filter;
        if (LabFileDialog.Open(host.Owner, NameOf(slot), filter) is not { } file || !Takes(file)) return;
        Put(slot, file);
        FilesChanged?.Invoke();
        _ = Paint();
    }

    private string NameOf(int slot) => Mode switch
    {
        TypeQaMode.Compare => slot == 0 ? Tr("앞 버전", "Earlier version") : Tr("뒤 버전", "Later version"),
        TypeQaMode.Font => Tr("폰트 파일", "Font file"),
        _ => Tr("글자 이미지", "Glyph picture"),
    };

    // ── the canvas ──────────────────────────────────────────────────────────────────────────────

    /// What lies over the canvas: the drop place while nothing is in, a font's card, or nothing.
    public FrameworkElement? Cover()
    {
        if (Files.Count == 0)
            return Mode switch
            {
                TypeQaMode.Compare => new StudioDrop(StudioLook.PictureGlyph, Tr("앞 버전과 뒤 버전을 끌어다 놓기", "Drop the earlier and the later version"), StudioDrop.Paste, Fits, Accept, () => Pick(0)),
                TypeQaMode.Font => new StudioDrop(FontGlyph, Tr("폰트 파일을 여기로 끌어다 놓기", "Drop a font file here"), "TTF OTF TTC WOFF WOFF2", Fits, Accept, () => Pick(0)),
                _ => new StudioDrop(StudioLook.PictureGlyph, Tr("글자 이미지를 여기로 끌어다 놓기", "Drop a glyph picture here"), StudioDrop.Paste, Fits, Accept, () => Pick(0)),
            };
        return Mode == TypeQaMode.Font ? FontCard(Files[0]) : null;
    }

    /// The place for the version still missing, beside the one that is in; null when none is.
    public FrameworkElement? Missing()
    {
        int empty = Array.IndexOf(Slots, null);
        if (Files.Count == 0 || empty < 0) return null;
        return new StudioDropTile(StudioLook.PictureGlyph, empty == 0 ? Tr("앞 버전 놓기", "Drop the earlier version") : Tr("뒤 버전 놓기", "Drop the later version"), Fits, Accept, () => Pick(empty));
    }

    private static StackPanel FontCard(string file)
    {
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        var sample = Theme.T("Aa 가", 64, Theme.P.TextDim, Theme.Regular, false);
        sample.HorizontalAlignment = HorizontalAlignment.Center;
        stack.Children.Add(sample);
        var name = Theme.T(Path.GetFileName(file), 14, Theme.P.Text, Theme.Medium);
        name.HorizontalAlignment = HorizontalAlignment.Center;
        name.Margin = new Thickness(0, 14, 0, 0);
        stack.Children.Add(name);
        return stack;
    }

    // ── the right column ────────────────────────────────────────────────────────────────────────

    private async Task Paint()
    {
        string mode = Mode;
        if (questions?.Mode != mode) questions = null;
        string? wrong = null;
        if (TypeQaMode.Asks(mode) && questions is null)
        {
            var load = TypeQaIntake.Load(mode);
            if (!load.IsCompleted) Fill(Tr("질문을 불러오는 중", "Loading questions"));
            try
            {
                var read = await load;
                if (mode != Mode) return; // another way in was picked while they loaded
                questions = read;
            }
            catch (InvalidOperationException e)
            {
                Log.Error("type-qa questions", e);
                wrong = Tr("Type QA 엔진이 질문을 내지 못했습니다. 엔진을 다시 설치하세요.", "The Type QA engine returned no questions. Install the engine again.");
            }
        }
        Fill(wrong);
    }

    /// `instead`: words in the questions' place.
    private void Fill(string? instead)
    {
        bool single = TypeQaMode.Files(Mode) == 1 && Files.Count == 1;
        bool choosing = ways.IsKeyboardFocusWithin;
        ways.Set(Mode); // dropping a font or picture can change the choice too
        page.Clear().Title(LabKindText.Name(LabKind.TypeQa), null, single ? StudioLook.Key(Mode == TypeQaMode.Font ? FontGlyph : StudioLook.PictureGlyph, Tr("파일 바꾸기", "Change file"), _ => Pick(0)) : null);
        page.Section(Tr("측정 항목", "What to measure"), null, ways);
        if (choosing) ways.FocusChosen();
        if (Mode == TypeQaMode.Compare && Files.Count > 0) page.Section(Tr("파일", "Files"), null, FileLine(0), FileLine(1));
        if (instead is not null) page.Section(null, null, StudioProps.Words(instead, faint: true));
        else if (Asked is { } q)
            foreach (var question in TypeQaArgs.Applying(q, answers.Given)) page.Section(null, null, answers.Lines(question));
        page.Section("AI", null, new StudioAiField(session, host));
        if (Corrects)
            page.Section(Tr("반복 횟수", "Corrections"), null, StudioProps.Line(Tr("AI가 옮기고 다시 재기", "The AI moves and measures"),
                new StudioCount(rounds, LabRounds.Min, LabRounds.Max, n => rounds = n),
                Tr("AI가 글자를 옮기고 다시 재는 횟수", "How many times the AI moves glyphs and measures again")));
        Foot();
    }

    private FrameworkElement FileLine(int slot)
    {
        string? file = Slots[slot];
        var line = StudioProps.Line(NameOf(slot), StudioLook.Button(null, file is null ? Tr("고르기", "Choose") : Tr("바꾸기", "Change"), () => Pick(slot), 28));
        line.ToolTip = file;
        return line;
    }

    private void Foot() => page.Foot(StudioPages.Start(Why, Start));

    private TypeQaQuestions? Asked => TypeQaMode.Asks(Mode) ? questions : null;

    /// Whether 시작 runs correction rounds: a glyph picture whose made answer is one of the engine's hand-drawn kinds.
    private bool Corrects => Mode == TypeQaMode.Glyphs && Asked is { } q && q.Lettering.Contains(answers[TypeQaArgs.Made], StringComparer.Ordinal);

    /// Why 시작 can't run yet, or null.
    private string? Why
    {
        get
        {
            if (Slots.Any(s => s is null))
                return Mode switch
                {
                    TypeQaMode.Compare => Tr("두 버전을 놓으면 시작할 수 있습니다", "Add both versions to start"),
                    TypeQaMode.Font => Tr("폰트 파일을 놓으면 시작할 수 있습니다", "Add a font file to start"),
                    _ => Tr("이미지를 놓으면 시작할 수 있습니다", "Add a picture to start"),
                };
            if (!TypeQaMode.Asks(Mode)) return null;
            if (Asked is not { } q) return Tr("질문을 불러오는 중", "Loading questions");
            return TypeQaArgs.Missing(q, answers.Given) is { } text ? Tr("답할 질문 ", "Questions to answer ") + text : null;
        }
    }

    private void Start()
    {
        if (Why is not null) return;
        var given = new Dictionary<string, string>(StringComparer.Ordinal);
        if (Asked is { } q)
            foreach (var question in TypeQaArgs.Applying(q, answers.Given))
                if (answers.Given.TryGetValue(question.Id, out string? a)) given[question.Id] = question.Id == TypeQaArgs.TextId ? "" : a.Trim();
        string text = TypeQaMode.Asks(Mode) ? answers[TypeQaArgs.TextId] : "";
        Started?.Invoke(new TypeQaStart(Mode, Files, given, text, Corrects ? rounds : 0));
    }
}
