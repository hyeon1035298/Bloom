using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// The screen of Extract Taste: the start (a picture, a video or a site's address), then the taste on the canvas as its
/// pieces, with the pieces, colours and fonts to choose at the left and the chosen one at the right. While a run is on,
/// the canvas shows what it works from and then the pieces as each check draws them, with its steps at the right. The
/// run is TasteRunner's; a saved session shows its result as it was left.
internal sealed class TasteView : LabView
{
    /// How wide a piece's picture is read for its row at the left.
    private const int SmallWidth = 128;

    private readonly StudioStage stage = new(sheet: true);
    private readonly StudioProps page = new();
    private readonly TasteColumn column;
    private readonly TasteBoards boards;
    private readonly TastePanel panel;
    private readonly TasteRunner runner;
    private readonly SmoothBorder open, again;
    private IReadOnlyList<TastePiece> pieces = [];
    private IReadOnlyDictionary<string, BitmapSource> small = new Dictionary<string, BitmapSource>();
    private Dictionary<string, IReadOnlyList<IReadOnlyList<Rect>>>? uses;
    private TasteStartPage? start;
    private StudioProgress? steps;
    private CancellationTokenSource? stop;
    private TastePick? chosen;
    private int? checkedWith;

    public TasteView(LabSession session, ILabHost host) : base(session, host)
    {
        Children.Add(stage);
        column = new TasteColumn(hex => LabClipboard.Text(host, hex));
        column.Picked += Choose;
        boards = new TasteBoards(stage.Canvas);
        panel = new TastePanel(page, host) { Recolour = (c, hex) => Recolour(c, hex) };
        runner = new TasteRunner(session, OnProgress, () => Host.Saved(Session));
        stage.Canvas.Picked += (board, _) =>
        {
            if (Has) Choose(board is not null && pieces.Any(p => p.Id == board.Id) ? new TastePick(TastePickKind.Piece, board.Id) : null);
        };
        open = StudioLook.Button(G.NewWindow, Tr("브라우저에서 열기", "Open in browser"), () => Host.Open(TasteFiles.Canvas(Session)));
        again = StudioLook.Button(G.Restart, Tr("다시 하기", "Run again"), Again);
        if (Started) ShowResult();
        else ShowStart();
    }

    public override bool Busy => stop is not null;

    public override StudioStage Stage => stage;

    public override FrameworkElement? Choices => start is null && Has ? column.View : null;

    public override FrameworkElement Properties => page;

    public override IReadOnlyList<FrameworkElement> BarTools
    {
        get
        {
            var tools = new List<FrameworkElement>();
            if (Has && !Busy) tools.Add(again);
            if (File.Exists(TasteFiles.Canvas(Session))) tools.Add(open);
            return tools;
        }
    }

    public override string? InputName => start?.Input is not { } input ? null : input.Source == TasteSource.Url ? TasteMedia.Host(input.Input) : Path.GetFileNameWithoutExtension(input.Input);

    public override string? FollowUpHint => !Has ? null : chosen?.Kind switch
    {
        TastePickKind.Piece => Tr("이 조각을 어떻게 바꿀까요", "What should change in this piece?"),
        TastePickKind.Colour => Tr("이 색을 어떻게 바꿀까요", "What should change about this color?"),
        TastePickKind.Font => Tr("이 글꼴을 어떻게 바꿀까요", "What should change about this font?"),
        _ => base.FollowUpHint,
    };

    public override LabChosen? Chosen
    {
        get
        {
            if (!Has) return null;
            if (Piece is { } p) return new LabChosen(TasteBoards.ShortName(p.Name), $"The request is about the piece with the id \"{p.Id}\" ({p.Name}): change only that piece unless it says otherwise.", ChooseNothing);
            if (Colour is { } c) return new LabChosen(c.Role.Length > 0 ? c.Role : c.Hex.ToUpperInvariant(), $"The request is about the color {c.Hex} ({c.Role}), wherever the canvas uses it.", ChooseNothing);
            if (Font is { } f) return new LabChosen(f.Family, $"The request is about the font {f.Family}, wherever the canvas uses it.", ChooseNothing);
            return null;
        }
    }

    /// A canvas has been written.
    private bool Has => (!Busy || checkedWith is not null || ReferenceEquals(runner.Output, Session)) && File.Exists(TasteFiles.Canvas(runner.Output));

    private TastePiece? Piece => chosen is { Kind: TastePickKind.Piece } ? pieces.FirstOrDefault(p => p.Id == chosen.Key) : null;

    private TasteColor? Colour => chosen is { Kind: TastePickKind.Colour } ? runner.Summary.Colors.FirstOrDefault(c => c.Hex == chosen.Key) : null;

    private TasteFont? Font => chosen is { Kind: TastePickKind.Font } ? runner.Summary.Fonts.FirstOrDefault(f => f.Family == chosen.Key) : null;

    public override void Stop() => stop?.Cancel();

    public override bool Accept(IReadOnlyList<string> files) => start?.Take(files) == true;

    public override bool AcceptAddress(string address)
    {
        if (start is null) return false;
        start.TakeAddress(address);
        return true;
    }

    public override bool StartNow()
    {
        if (start?.Ready != true) return false;
        Begin();
        return Started;
    }

    /// The eyedropper on a colour of the taste chooses it.
    public override bool TakeColour(string hex)
    {
        if (!Has || runner.Summary.Colors.FirstOrDefault(c => TasteUses.Same(c.Hex, hex)) is not { } known) return false;
        Choose(new TastePick(TastePickKind.Colour, known.Hex));
        return true;
    }

    public override Task<string?> FollowUp(string text, IReadOnlyList<string> files, CancellationToken ct) =>
        Busy || !Has ? Task.FromResult<string?>(null) : Work(token => runner.Change(text, files, token), ct);

    // ── the start ───────────────────────────────────────────────────────────────────────────────

    private void ShowStart()
    {
        start = new TasteStartPage(Session, Host, page);
        start.StartRequested += Begin;
        start.FileChanged += () =>
        {
            stage.Cover(start?.Cover());
            boards.ShowSources(start?.File is { } file && TasteMedia.Kind(file) == TasteSource.Picture ? [(Tr("원본", "Original"), file)] : []);
            Touch();
        };
        stage.Cover(start.Cover());
    }

    private void Begin()
    {
        if (start is not { Ready: true, Input: { } input }) return;
        start = null;
        stage.Cover(null);
        _ = Run(input.Source, input.Input);
    }

    // ── the run ─────────────────────────────────────────────────────────────────────────────────

    /// Starts the same input over in this session (a failed or stopped run, or one the user wants again).
    internal void Again()
    {
        if (Busy || !Started) return;
        var source = TasteSources.FromKey(Session.Options.GetValueOrDefault(TasteSources.OptionKey)) ?? TasteSource.Url;
        string? input = source == TasteSource.Url ? Session.Options.GetValueOrDefault(TasteSources.AddressKey) : Session.Inputs.Select(i => Path.Combine(Session.Folder, i)).FirstOrDefault();
        if (input is null) return;
        if (runner.HasResult && ConfirmWindow.Ask(Host.Owner, Tr("결과를 새로 만듭니다", "Make the result again?"),
            Tr("새 결과가 나오면 지금 결과와 직접 고친 내용은 사라집니다.", "The current result and your edits are replaced once the new one is ready."),
            MessageBoxResult.Cancel, (Tr("새로 만들기", "Make again"), MessageBoxResult.Yes, ButtonTone.Accent),
            (Tr("취소", "Cancel"), MessageBoxResult.Cancel, ButtonTone.Plain)) != MessageBoxResult.Yes) return;
        if (Busy || LabStore.Deleted(Session)) return;
        chosen = null;
        pieces = [];
        _ = Run(source, input);
    }

    private Task Run(TasteSource source, string input) => Work(async token =>
    {
        await runner.Run(source, input, token);
        if (Session.Status != LabStatus.Done) chosen = null; // show the reason even if a draft piece was chosen
        return null;
    }, CancellationToken.None);

    private async void Recolour(TasteColor colour, string hex)
    {
        hex = hex.ToLowerInvariant();
        if (Busy || hex == colour.Hex) return;
        if (runner.Summary.Colors.Any(c => c.Hex == hex))
        {
            // two colours of one hex could not be told apart afterwards
            Host.Toast(Tr("이미 사용 중인 색입니다.", "This color is already in use."));
            ShowChosen();
            return;
        }
        chosen = new TastePick(TastePickKind.Colour, hex);
        string? wrong = await Work(token => runner.Recolour(colour, hex, token), CancellationToken.None);
        if (Colour is null) Choose(new TastePick(TastePickKind.Colour, colour.Hex));
        if (wrong is not null) Host.Toast(wrong);
    }

    /// One piece of work on the canvas under 정지: the steps show while it runs, the result as it then is after it.
    private async Task<string?> Work(Func<CancellationToken, Task<string?>> work, CancellationToken ct)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
        stop = linked;
        checkedWith = null;
        var going = work(linked.Token);
        steps = new StudioProgress(Session, FixRound);
        ShowWork();
        Host.Relayout(this);
        try
        {
            return await going;
        }
        finally
        {
            stop = null;
            steps.Let();
            steps = null;
            Host.Saved(Session); // the runner's last save came while still busy: a screen left off-screen is let go now
            ShowResult();
            Host.Relayout(this);
        }
    }

    /// "1회차" after a 고치기.
    private string? FixRound(LabChatEntry e)
    {
        string fix = TasteStage.Fix.Name();
        if (e.Name != fix) return null;
        int before = LabChat.Of(Session).RunSteps.TakeWhile(s => !ReferenceEquals(s, e)).Count(s => s.Name == fix);
        return Tr($"{before + 1}회차", $"Round {before + 1}");
    }

    /// The run moved on: what it works from stands on the canvas until a check has drawn the pieces, then they do.
    private void OnProgress(TasteProgress p)
    {
        if (steps is null) return;
        if (p.Problems is not null && p.Problems != checkedWith || p.Problems is not null && p.StateOf(TasteStage.Fix) == TasteStepState.Running)
        {
            checkedWith = p.Problems;
            Read();
        }
        ShowWork();
        Touch();
    }

    // ── what is shown ───────────────────────────────────────────────────────────────────────────

    private void ShowWork()
    {
        if (steps is null) return;
        if (pieces.Count == 0 || !Has)
        {
            boards.ShowSources(TasteShots.Of(Session));
            StudioPages.Running(page, steps, Stop);
            return;
        }
        ShowChosen();
    }

    /// The taste as its files have it, or why there is none.
    private void ShowResult()
    {
        if (!Has)
        {
            pieces = [];
            boards.ShowSources(TasteShots.Of(Session));
            StudioPages.Failed(page, LabKind.Taste, Ended ?? Tr("결과가 없습니다. 다시 시도하세요.", "There is no result. Please try again."), Again);
            Touch();
            return;
        }
        Read();
        ShowChosen();
    }

    /// Why the last run ended before its end; null when it did not.
    private string? Ended => Session.Status switch
    {
        LabStatus.Stopped => Tr("정지됨. 다시 하기를 누르면 처음부터 다시 시작합니다.", "Stopped. Run again starts over."),
        LabStatus.Failed => Session.Error,
        _ => null,
    };

    /// The pieces as the last check drew them, on the canvas and at the left; what the run worked from where no picture
    /// of the taste was left.
    private void Read()
    {
        var now = TastePieces.Read(runner.Output);
        bool same = now.SequenceEqual(pieces);
        pieces = now;
        if (!same)
        {
            uses = null;
            small = new Dictionary<string, BitmapSource>();
        }
        string? whole = File.Exists(TasteFiles.Preview(runner.Output)) ? TasteFiles.Preview(runner.Output) : null;
        if (pieces.Count == 0 && whole is null) boards.ShowSources(TasteShots.Of(Session));
        else boards.Show(pieces, whole, Session.Title);
        column.Show(pieces, runner.Summary, small, chosen);
        if (small.Count < pieces.Count) _ = ReadSmall(now);
    }

    private async Task ReadSmall(IReadOnlyList<TastePiece> list)
    {
        var read = await Task.Run(() =>
        {
            var found = new Dictionary<string, BitmapSource>();
            foreach (var p in list)
                if (PictureFiles.Load(p.Shot, SmallWidth) is { } picture) found[p.Id] = picture;
            return found;
        });
        if (!ReferenceEquals(list, pieces)) return;
        small = read;
        column.Show(pieces, runner.Summary, small, chosen);
    }

    /// The right column over what is chosen, and its marks on the canvas.
    private void ShowChosen()
    {
        boards.Frame(Piece?.Id);
        MarkUses();
        if (Piece is { } p) panel.ShowPiece(p, stage.Canvas.Boards.FirstOrDefault(b => b.Id == p.Id)?.Note ?? "");
        else if (Colour is { } c) panel.ShowColour(c, uses is null || PlacesOf(c).Values.Any(v => v.Count > 0), types: !Busy);
        else if (Font is { } f) panel.ShowFont(f);
        else panel.ShowAll(Session.Title, runner.Summary, Busy ? null : Ended);
        if (steps is not null) panel.Working(steps, Stop);
        Touch();
    }

    private void MarkUses()
    {
        if (Colour is not { } c)
        {
            boards.Mark(null);
            return;
        }
        if (uses is null)
        {
            boards.Mark(null);
            _ = ReadUses();
            return;
        }
        boards.Mark(PlacesOf(c));
    }

    private Dictionary<string, IReadOnlyList<Rect>> PlacesOf(TasteColor c)
    {
        int at = runner.Summary.Colors.ToList().FindIndex(x => x.Hex == c.Hex);
        return uses!.Where(u => at >= 0 && at < u.Value.Count).ToDictionary(u => u.Key, u => u.Value[at]);
    }

    /// Looks for the colours in the pieces' pictures, once for the pieces as they are.
    private async Task ReadUses()
    {
        var hexes = runner.Summary.Colors.Select(c => c.Hex).ToList();
        var files = stage.Canvas.Boards.Where(b => b.Picture?.File is not null).Select(b => (b.Id, File: b.Picture!.File!)).ToList();
        var list = pieces;
        var found = await Task.Run(() =>
        {
            var by = new Dictionary<string, IReadOnlyList<IReadOnlyList<Rect>>>();
            foreach (var (id, file) in files)
                if (PictureFiles.Load(file, TasteUses.ReadWidth) is { } picture) by[id] = TasteUses.Find(picture, hexes);
            return by;
        });
        if (!ReferenceEquals(list, pieces)) return;
        uses = found;
        if (Colour is not null) ShowChosen();
    }

    // ── choosing ────────────────────────────────────────────────────────────────────────────────

    private void Choose(TastePick? pick)
    {
        chosen = pick;
        column.Choose(pick);
        ShowChosen();
        if (pick is { Kind: TastePickKind.Piece }) stage.Canvas.Reveal();
    }

    private void ChooseNothing() => Choose(null);

    internal override bool ChooseForQa()
    {
        if (runner.Summary.Colors.Count == 0) return false;
        Choose(new TastePick(TastePickKind.Colour, runner.Summary.Colors[Math.Min(3, runner.Summary.Colors.Count - 1)].Hex));
        return true;
    }

    /// A hex typed for the chosen colour; the headless browser draws the pieces again, no AI is asked.
    internal void RecolourForQa(string hex)
    {
        if (Colour is { } c) Recolour(c, hex);
    }
}
