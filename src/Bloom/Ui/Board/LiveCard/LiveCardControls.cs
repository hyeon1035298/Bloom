using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Bloom.Board.OpenUi;
using Bloom.Core;

namespace Bloom.Ui.Board;

/// The controls of one build of a LiveCardView: one Bloom control per node of the session's tree (the layout parts in
/// LiveCardControls.Layout.cs, words, pictures and gauges in LiveCardControls.Content.cs, inputs, buttons and forms in
/// LiveCardControls.Inputs.cs, tables and charts in LiveCardControls.Data.cs), each with what shows a later tree of the
/// same shape in place, the text boxes, and the buttons. A node is known by its place in the tree (the child indexes
/// down from the root), so a later tree of the same shape finds the control each of its nodes was built as. A rebuild
/// makes a new one.
internal sealed partial class LiveCardControls
{
    /// Type sizes: body text, captions and the words of a control (a field's label, a chip).
    public const double BodySize = 12.5, CaptionSize = 11, LabelSize = 11.5;

    /// An icon shape's own box: IconBox draws a shape given in these units.
    private const double IconUnits = 24;

    /// Shown faint while a button cannot be pressed (an AI button while the board AI answers, any button in a preview).
    private const double DisabledOpacity = 0.45;

    /// Props a later tree may change and the controls show in place; a change in any other prop rebuilds.
    private static readonly HashSet<string> LiveProps = new(StringComparer.Ordinal)
    {
        "text", "label", "value", "placeholder", "hex", "hint", "description", "alt", "max",
    };

    private readonly LiveCardView view;
    private readonly LiveCardKit kit;
    private readonly Dictionary<OpenUiNode, string> places = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, Action<OpenUiNode>> updaters = new(StringComparer.Ordinal);
    private readonly List<LiveCardTextEntry> texts = [];
    private readonly List<ButtonState> buttons = [];
    private bool agentLocked, preview;

    public LiveCardControls(LiveCardView view, LiveCardKit kit, bool preview)
    {
        this.view = view;
        this.kit = kit;
        this.preview = preview;
    }

    public IEnumerable<LiveCardTextEntry> Entries => texts;

    /// The box of an Input, a TextArea or a DatePicker shown now that `name` finds: its $variable, its field name, its
    /// statement or its component.
    public LiveCardTextEntry? Text(string name) => texts.Find(e => e.Key == name) ?? texts.Find(e => e.Answers(name));

    /// The control for the tree under `root`.
    public FrameworkElement Build(OpenUiNode root)
    {
        ArgumentNullException.ThrowIfNull(root);
        Index(root, places);
        return Part(root);
    }

    /// Shows `session`'s tree (of the same shape as the one built) in the controls as they are.
    public void Update(OpenUiSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.Root is not { } root) return;
        var next = new Dictionary<OpenUiNode, string>(ReferenceEqualityComparer.Instance);
        Index(root, next);
        foreach (var (node, place) in next)
            if (updaters.TryGetValue(place, out var update)) update(node);
    }

    /// While the board AI answers, every button that calls an agent takes no presses.
    public void LockAgent(bool locked)
    {
        agentLocked = locked;
        foreach (var button in buttons) SyncEnabled(button);
    }

    /// A preview draws every button locked; a preview that became the real card takes presses again.
    public void SetPreview(bool on)
    {
        preview = on;
        foreach (var button in buttons) SyncEnabled(button);
    }

    /// The tree's shape: every node's type and place, and each prop the controls do not show in place. Two trees of the
    /// same shape are shown by the same controls.
    public static string Signature(OpenUiSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var shape = new StringBuilder();
        if (session.Root is not { } root)
        {
            if (session.Errors.FirstOrDefault(e => !e.IsWarning) is { } error) shape.Append('!').Append(error.Message);
            return shape.ToString();
        }
        Shape(root, shape);
        return shape.ToString();
    }

    // ── shared pieces ───────────────────────────────────────────────────────────────────────────

    /// `element` keeps a press to itself: the board under the card does not start a selection or a drag from it.
    internal static T KeepPress<T>(T element) where T : UIElement
    {
        element.MouseLeftButtonDown += (_, e) => e.Handled = true;
        return element;
    }

    /// `element` runs `press` when the left button is let go over it, and keeps the press from the board.
    internal static T Pressable<T>(T element, Action press) where T : UIElement
    {
        KeepPress(element);
        element.MouseLeftButtonUp += (_, e) =>
        {
            if (!element.IsEnabled) return;
            press();
            e.Handled = true;
        };
        return element;
    }

    /// A shape in a 24 by 24 box drawn `side` across in `fill`; an empty box of that size when there is no shape.
    internal static Viewbox IconBox(Geometry? shape, double side, Brush fill)
    {
        var path = new Path { Data = shape, Fill = fill };
        var canvas = new Canvas { Width = IconUnits, Height = IconUnits };
        canvas.Children.Add(path);
        return new Viewbox { Width = side, Height = side, Child = canvas, VerticalAlignment = VerticalAlignment.Center };
    }

    /// The view the controls write to and press through.
    internal LiveCardView View => view;

    /// Links, the clipboard and the culture.
    internal LiveCardKit Kit => kit;

    /// True while the board AI answers on the board.
    internal bool AgentLocked => agentLocked;

    /// The control for one node: a data part (Table, a chart) if it is one, else the part of its type; a type with
    /// nothing to draw on its own (an item a group reads, a component no library defines) is an empty box.
    private FrameworkElement Part(OpenUiNode node) => DataPart(node) ?? node.Type switch
    {
        "Stack" => Stack(node),
        "Card" => Card(node),
        "Tabs" => Tabs(node),
        "Accordion" => Accordion(node),
        "Separator" => Separator(node),
        "TextContent" => TextContent(node),
        "Image" => Image(node),
        "Progress" => Progress(node),
        "ColorSwatch" => Swatch(node),
        "Form" => Form(node),
        "FormControl" => FormControl(node),
        "Input" => Input(node),
        "TextArea" => TextArea(node),
        "CheckBoxGroup" => CheckBoxGroup(node),
        "RadioGroup" => RadioGroup(node),
        "Slider" => Slider(node),
        "DatePicker" => DatePicker(node),
        "Button" => Button(node),
        "Buttons" => Buttons(node),
        _ => new Border(),
    };

    /// Every node under `root` with its place: the child indexes from the root, as Children lists them.
    private static void Index(OpenUiNode root, Dictionary<OpenUiNode, string> into)
    {
        var stack = new Stack<(OpenUiNode Node, string Place)>();
        stack.Push((root, "0"));
        while (stack.Count > 0)
        {
            var (node, place) = stack.Pop();
            if (!into.TryAdd(node, place)) continue; // a node shown twice keeps its first place
            int i = 0;
            foreach (var child in node.Children()) stack.Push((child, place + "." + (i++).ToString(CultureInfo.InvariantCulture)));
        }
    }

    private static void Shape(OpenUiNode node, StringBuilder shape)
    {
        shape.Append(node.Type).Append('(');
        if (DrawsInPlace(node))
        {
            shape.Append("~)");
            return;
        }
        foreach (var (key, value) in node.Props)
        {
            shape.Append(key).Append('=');
            if (LiveProps.Contains(key) && value.Kind is not (OpenUiValueKind.Node or OpenUiValueKind.Array or OpenUiValueKind.Object)) shape.Append('~');
            else Shape(value, shape);
            shape.Append(';');
        }
        shape.Append(')');
    }

    private static void Shape(OpenUiValue value, StringBuilder shape)
    {
        switch (value.Kind)
        {
            case OpenUiValueKind.Node:
                Shape(value.Node!, shape);
                break;
            case OpenUiValueKind.Array:
                shape.Append('[');
                foreach (var item in value.Items)
                {
                    Shape(item, shape);
                    shape.Append(',');
                }
                shape.Append(']');
                break;
            case OpenUiValueKind.Object:
                shape.Append('{');
                foreach (var (key, field) in value.Fields)
                {
                    shape.Append(key).Append(':');
                    Shape(field, shape);
                    shape.Append(',');
                }
                shape.Append('}');
                break;
            case OpenUiValueKind.Action:
                // the plan itself runs from the node the control holds now; what kind of button it makes is shape
                shape.Append("act:").Append(CallsAgent(value) ? 'a' : 'l');
                break;
            case OpenUiValueKind.Binding:
                shape.Append("bind:").Append(value.Target);
                break;
            case OpenUiValueKind.Expression:
                shape.Append("expr");
                break;
            default:
                shape.Append(value);
                break;
        }
    }

    /// True when an action plan sends something to the AI.
    private static bool CallsAgent(OpenUiValue action) => action.Steps.Any(s => s.Kind == OpenUiActionStepKind.ToAssistant);

    /// Registers what shows a later node of the same place in the control built for `node`.
    private void OnUpdate(OpenUiNode node, Action<OpenUiNode> update)
    {
        if (places.TryGetValue(node, out string? place)) updaters[place] = update;
    }

    /// A place-independent name for a node whose control keeps a choice across rebuilds (an open section, a tab).
    private string KeyOf(OpenUiNode node) => node.ComponentId ?? node.StatementId ?? (places.TryGetValue(node, out string? place) ? place : node.Type);

    /// A prop's value as shown: a prop given a $variable holds a binding, which shows the variable's value.
    private static OpenUiValue Shown(OpenUiNode node, string key) => node.Prop(key) is { Kind: OpenUiValueKind.Binding } bound ? bound.Current ?? OpenUiValue.Null : node.Prop(key);

    private static string? Str(OpenUiNode node, string key) => Shown(node, key) is { Kind: OpenUiValueKind.String } v ? v.Text : null;

    /// A prop as words: a string as it is, a number as JavaScript writes it, anything else empty.
    private static string Words(OpenUiNode node, string key) => Shown(node, key) switch
    {
        { Kind: OpenUiValueKind.String } s => s.Text!,
        { Kind: OpenUiValueKind.Number } n => OpenUiCoercion.NumberToString(n.Number),
        _ => "",
    };

    private static double? Num(OpenUiNode node, string key) => Shown(node, key).AsNumber() is { } n && double.IsFinite(n) ? n : null;

    private static bool Bool(OpenUiNode node, string key) => Shown(node, key) is { Kind: OpenUiValueKind.Boolean, Boolean: true };

    /// The nodes of a prop that holds a list of components (or one).
    private static List<OpenUiNode> Nodes(OpenUiNode node, string key) => [.. OpenUiNode.NodesIn(node.Prop(key))];

    /// A field's or a group's label above it (none when the label is empty).
    private static TextBlock Caption(string? text)
    {
        var caption = Theme.T("", LabelSize, Theme.P.TextFaint, Theme.Regular, false);
        caption.TextWrapping = TextWrapping.Wrap;
        caption.Margin = new Thickness(0, 0, 0, 5);
        SetCaption(caption, text);
        return caption;
    }

    private static void SetCaption(TextBlock caption, string? text)
    {
        caption.Text = Hangul.KeepAll(text ?? "");
        caption.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    /// The line under an input that says what its rules found (red), hidden when they pass.
    private static TextBlock Problem()
    {
        var line = Theme.T("", CaptionSize, Theme.P.Danger, Theme.Regular, false);
        line.TextWrapping = TextWrapping.Wrap;
        line.Margin = new Thickness(0, 4, 0, 0);
        line.Visibility = Visibility.Collapsed;
        return line;
    }

    private static void SetProblem(TextBlock line, string? text)
    {
        line.Text = Hangul.KeepAll(text ?? "");
        line.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    /// Words with the simple Markdown a TextContent may hold ("# " to "### " before the text, "**" round a run, and
    /// [words](https://...) as a link that opens in the browser) at the size its variant asks for; a tinted TextBlock (a
    /// button's) keeps its own size and ink.
    private void SetText(TextBlock block, string text, string? size)
    {
        bool small = size is "small" or "small-heavy";
        double points = size switch { "small" or "small-heavy" => CaptionSize, "large" or "large-heavy" => LargeSize, _ => BodySize };
        var weight = size is "small-heavy" or "large-heavy" ? Theme.Semi : Theme.Regular;
        string words = text;
        if (words.StartsWith('#'))
        {
            int level = 0;
            while (level < words.Length && level < 3 && words[level] == '#') level++;
            if (level < words.Length && words[level] == ' ')
            {
                words = words[(level + 1)..];
                points = level switch { 1 => 17, 2 => 15, _ => 13.5 };
                weight = Theme.Semi;
                small = false;
            }
        }
        if (!ReferenceEquals(block.Tag, Tinted))
        {
            block.FontSize = points;
            block.FontWeight = weight;
            block.Foreground = small ? Theme.P.TextDim : Theme.P.Text;
        }
        block.Inlines.Clear();
        string[] runs = words.Split("**");
        for (int i = 0; i < runs.Length; i++)
        {
            if (runs[i].Length == 0) continue;
            // an odd run sits between a pair of "**"; a last one without its closing pair stays as typed
            bool bold = i % 2 == 1 && i < runs.Length - 1;
            string run = i % 2 == 1 && !bold ? "**" + runs[i] : runs[i];
            AddRuns(block, run, bold ? Theme.Semi : block.FontWeight);
        }
    }

    /// `text` as runs of `weight`, each [words](url) in it a link when the url is http or https.
    private void AddRuns(TextBlock block, string text, FontWeight weight)
    {
        int at = 0;
        while (at < text.Length)
        {
            var link = LinkAt(text, at);
            if (link is not { } found)
            {
                block.Inlines.Add(new Run(Hangul.KeepAll(text[at..])) { FontWeight = weight });
                return;
            }
            if (found.Start > at) block.Inlines.Add(new Run(Hangul.KeepAll(text[at..found.Start])) { FontWeight = weight });
            block.Inlines.Add(Link(found.Words, found.Url, weight));
            at = found.End;
        }
    }

    /// The next [words](url) from `from` whose url Bloom opens; null when there is none.
    private static (int Start, int End, string Words, string Url)? LinkAt(string text, int from)
    {
        for (int open = text.IndexOf('[', from); open >= 0; open = text.IndexOf('[', open + 1))
        {
            int close = text.IndexOf("](", open + 1, StringComparison.Ordinal);
            if (close < 0) return null;
            int end = text.IndexOf(')', close + 2);
            if (end < 0) return null;
            string url = text[(close + 2)..end];
            if (Bloom.Board.App.BoardUiUrls.Link(url) is not { } link || close == open + 1) continue;
            return (open, end + 1, text[(open + 1)..close], link);
        }
        return null;
    }

    /// A link in the accent that opens `url` through the kit's shell; its press never reaches the board.
    private Hyperlink Link(string words, string url, FontWeight weight)
    {
        var link = new Hyperlink(new Run(Hangul.KeepAll(words)) { FontWeight = weight })
        {
            Foreground = Theme.P.AccentText,
            TextDecorations = null,
            Cursor = Cursors.Hand,
            ToolTip = url,
            Focusable = false,
        };
        link.MouseLeftButtonDown += (_, e) => e.Handled = true;
        link.Click += (_, _) => kit.Shell.OpenLink(url);
        return link;
    }

    /// Marks a TextBlock whose size and ink its button set (SetText leaves them).
    private static readonly object Tinted = new();

    private void SyncEnabled(ButtonState button)
    {
        bool agentWaits = button.CallsAgent && agentLocked;
        bool on = !preview && !agentWaits;
        button.Face.IsEnabled = on;
        button.Face.Opacity = on ? 1 : DisabledOpacity;
        button.Face.Cursor = on ? Cursors.Hand : Cursors.Arrow;
        ToolTipService.SetShowOnDisabled(button.Face, true);
        button.Face.ToolTip = agentWaits && !preview ? Tr("이 보드에서 AI가 답하는 중에는 누를 수 없습니다.", "Not available while the AI answers on this board.") : null;
    }

    /// A button and what decides whether it takes presses: the preview, and the agent lock when it calls an agent.
    private sealed class ButtonState(InvokeBorder face)
    {
        public InvokeBorder Face { get; } = face;

        public bool CallsAgent { get; set; }
    }
}
