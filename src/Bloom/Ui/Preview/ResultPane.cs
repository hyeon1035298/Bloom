using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Bloom.Search;

namespace Bloom.Ui;

/// The right half of a typed search: the chosen result large, what is in it or what it does under that, and its other
/// steps under the last of these. The search line keeps the focus and the list the selection; here only the mouse acts.
internal sealed class ResultPane : Grid
{
    /// Between the head, a card, words and facts; between cards.
    private const double Part = 20, CardGap = 8;

    /// A header's own room above its words; over the steps, where a card is the last part.
    internal const double HeaderAbove = 23, UnderCard = 12;

    /// The steps keep their keys on up to so many lines, except under open windows, which need the room more.
    private const int StepLines = 2;

    private readonly ContentControl head = new() { Focusable = false };
    private readonly StackPanel parts = new();
    private readonly ScrollViewer scroll;
    private readonly QuietRow steps = new();

    private readonly List<Row> rows = new();
    private readonly List<NoteCard> cards = new();
    private readonly List<WindowTile> tiles = new();
    private string? key; // what is drawn now (KeyOf); null: nothing
    private IReadOnlyList<ActionItem> stepsDrawn = [];

    /// The head's button; one of the steps; something inside was clicked, or clicked with the right button.
    public Action? Primary;
    public Action<ActionItem>? Step;
    public Action<ResultItem>? Pressed, MenuAsked;

    public ResultPane()
    {
        for (int i = 0; i < 3; i++) RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Children.Add(head);
        // to the window's edge and the footer, so its thumb stands where the list's does; a row's plane goes past its words
        scroll = new ScrollViewer
        {
            Content = parts,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false,
            Template = Launcher.ThinScroll(),
        };
        SetRow(scroll, 1);
        Children.Add(scroll);
        SetRow(steps, 2);
        Children.Add(steps);
        LayOut();
        WindowPictures.KeptWhile(this);
    }

    /// The margins of the style shown.
    public void LayOut()
    {
        Margin = Pad;
        bool last = steps.Children.Count == 0; // nothing under the parts: they go on to the footer
        parts.Margin = new Thickness(0, 0, Pad.Right - LauncherSpace.RowPad, last ? Pad.Bottom : 0);
        scroll.Margin = new Thickness(-LauncherSpace.RowPad, 0, -Pad.Right, last ? -Pad.Bottom : 0);
        steps.Margin = new Thickness(0, last ? 0 : parts.Children.Count > 0 && parts.Children[^1] is not (TextBlock or FactRow) ? UnderCard : Part, 0, 0);
    }

    /// The parts are as tall as they are, with the steps right under them, up to what the head and the steps leave: from
    /// there on they scroll and the steps stay in sight.
    protected override Size MeasureOverride(Size constraint)
    {
        var free = new Size(constraint.Width, double.PositiveInfinity);
        head.Measure(free);
        steps.Measure(free);
        scroll.MaxHeight = Math.Max(0, Math.Floor(constraint.Height - head.DesiredSize.Height - steps.DesiredSize.Height - scroll.Margin.Top - scroll.Margin.Bottom));
        if (tiles.Count > 2)
        {
            // An app's open windows come first, immediately under their section heading.
            var heading = parts.Children[0];
            heading.Measure(free);
            double room = scroll.MaxHeight - heading.DesiredSize.Height - parts.Margin.Bottom;
            foreach (var tile in tiles) tile.FitTwoRows(room);
        }
        return base.MeasureOverride(constraint);
    }

    /// From its edge to what is in it.
    private static Thickness Pad => LauncherSpace.PreviewPad;

    /// The result shown, or null.
    public string? ShownId { get; private set; }

    /// `p`, the preview of `item`, drawn; the same picture as the one that stands stays as it is, over this moment's
    /// items. null clears the pane.
    public void Show(ResultPreview? p, ResultItem? item)
    {
        if (p is null || item is null)
        {
            if (key is null) return;
            key = ShownId = null;
            Clear();
            return;
        }
        string now = KeyOf(p, item);
        if (now == key)
        {
            Renew(p);
            return;
        }
        if (item.Id != ShownId) scroll.ScrollToTop();
        key = now;
        ShownId = item.Id;
        Clear();
        Draw(p, item);
    }

    /// Once a second: the time left on a timer inside.
    public void Tick()
    {
        foreach (var r in rows) r.Tick?.Invoke();
    }

    private void Clear()
    {
        head.Content = null;
        parts.Children.Clear();
        steps.Show(null, _ => { });
        rows.Clear();
        cards.Clear();
        tiles.Clear();
    }

    private void Renew(ResultPreview p)
    {
        foreach (var (row, item) in rows.Zip(p.Inside.SelectMany(s => s.Items))) row.Reuse(item);
        foreach (var (card, made) in cards.Zip(p.Cards)) card.Item = made.Item;
        foreach (var (tile, window) in tiles.Zip(p.Windows)) tile.Item = window;
        RenewSteps(stepsDrawn, p.Steps);
    }

    /// The steps whose buttons stand do what this moment's do: an earlier one may hang on what is gone, a clip copied again.
    internal static void RenewSteps(IReadOnlyList<ActionItem> drawn, IReadOnlyList<ActionItem> now)
    {
        foreach (var (step, fresh) in drawn.Zip(now)) (step.Run, step.StayOpen) = (fresh.Run, fresh.StayOpen);
    }

    private void Draw(ResultPreview p, ResultItem item)
    {
        var primary = item.Run is null || item.PrimaryLabel.Length == 0 ? null : ActionButton.Primary(item.PrimaryLabel, "Enter", () => Primary?.Invoke());
        head.Content = new PreviewHead(p.LargeIcon ? LargeIcon.Of(p.Icon, Icons.HeadTile) : Icons.OnTile(p.Icon, Icons.HeadTile), p.Title, p.About, primary);
        if (p.Lead is { } lead) Add(new LeadCard(lead), Part);
        if (p.Text is { Length: > 0 } text) Add(TextCard.Of(text, p.Code), Part);
        if (p.Words is { Length: > 0 } words) Add(PreviewText.Block(words, 14, Theme.P.TextDim, 22), Part);
        if (!p.FactsLast) DrawFacts(p);
        if (p.Cards.Count > 0) DrawCards(p);
        if (p.Windows.Count > 0)
        {
            bool itself = item.Kind == ItemKind.Window; // the head names it: its picture has the pane's whole width
            if (!itself) AddHeader(WindowTile.Title);
            Add(WindowTile.Lines(p.Windows, w => Pressed?.Invoke(w), w => MenuAsked?.Invoke(w), tiles.Add, itself ? 1 : 2), itself ? Part : 0);
        }
        foreach (var section in p.Inside) DrawRows(section);
        if (p.FactsLast) DrawFacts(p);
        stepsDrawn = p.Steps;
        steps.KeyedLines = p.Windows.Count > 0 ? 1 : StepLines;
        steps.Show(p.Steps, step => Step?.Invoke(step));
        LayOut();
    }

    private void DrawFacts(ResultPreview p)
    {
        if (p.Facts.Count == 0) return;
        var facts = new FactRow();
        foreach (var (label, value) in p.Facts) facts.Add(label, value);
        Add(facts, Part);
    }

    /// A part on the words' line, `above` under the one before it.
    private void Add(FrameworkElement part, double above)
    {
        part.Margin = new Thickness(LauncherSpace.RowPad, above, LauncherSpace.RowPad, 0);
        parts.Children.Add(part);
    }

    private void AddHeader(string title, string? note = null)
    {
        var header = Section2.Header(title, note);
        header.Margin = new Thickness(LauncherSpace.RowPad, HeaderAbove, LauncherSpace.RowPad, LauncherSpace.HeadBelow);
        parts.Children.Add(header);
    }

    private void DrawCards(ResultPreview p)
    {
        if (p.CardsTitle is { } title) AddHeader(title);
        for (int i = 0; i < p.Cards.Count; i++)
        {
            var card = new NoteCard(p.Cards[i], first: i == 0);
            card.Clicked = () => Pressed?.Invoke(card.Item);
            card.RightClicked = () => MenuAsked?.Invoke(card.Item);
            cards.Add(card);
            Add(card, i == 0 ? 0 : CardGap);
        }
    }

    private void DrawRows(Section section)
    {
        AddHeader(section.Title ?? "", section.Note);
        Add(new RowsCard(section.Items, item => Pressed?.Invoke(item), item => MenuAsked?.Invoke(item), rows.Add), 0);
    }

    /// Everything that is drawn, as one text: two previews with the same one look the same. The style and the theme are in
    /// it for the corners and fills worked out as it is drawn.
    internal static string KeyOf(ResultPreview p, ResultItem item)
    {
        const char next = '\u001f';
        var chosen = new Section(p.Title, p.About) { Items = { item } };
        var b = new System.Text.StringBuilder(Launcher.SectionKey(chosen, out _)).Append(next).Append(UiStyle.Key).Append(Theme.P.Dark).Append(Core.Lang.Code);
        if (p.Lead is { } lead) b.Append(next).Append(lead.Above).Append(next).Append(lead.Text).Append(next).Append(lead.Below);
        b.Append(next).Append(p.Text).Append(p.Code).Append(next).Append(p.Words).Append(next).Append(p.CardsTitle);
        foreach (var (label, value) in p.Facts) b.Append(next).Append(label).Append(next).Append(value);
        foreach (var card in p.Cards) b.Append(next).Append(card.Item.Id).Append(next).Append(card.Item.Title).Append(next).Append(card.Item.Subtitle).Append(next).Append(card.Body);
        foreach (var window in p.Windows) b.Append(next).Append(window.Id).Append(next).Append(window.Title).Append(next).Append(window.Accessory);
        foreach (var section in p.Inside) b.Append(Launcher.SectionKey(section, out _));
        foreach (var step in p.Steps) b.Append(next).Append(step.Title).Append(step.Keys);
        return b.ToString();
    }
}
