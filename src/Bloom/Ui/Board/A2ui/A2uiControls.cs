using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Bloom.Board.A2ui;
using Bloom.Core;

namespace Bloom.Ui.Board;

/// The controls of one build of an A2uiView: one Bloom control per resolved node (the layout parts in
/// A2uiControls.Layout.cs, words, pictures and gauges in A2uiControls.Content.cs, inputs and buttons in
/// A2uiControls.Inputs.cs), each with what shows a later state of the same node in place, the text boxes by node, the
/// buttons that call an agent, and which buttons are a Modal's trigger. A rebuild makes a new one.
internal sealed partial class A2uiControls
{
    /// Type sizes: body text, captions and the words of a control (a field's label, a chip).
    public const double BodySize = 12.5, CaptionSize = 11, LabelSize = 11.5;

    /// Space between a Column's parts, between a Row's, and between the lines of a list of check boxes (they carry
    /// their own padding).
    private const double ColumnGap = 9, RowGap = 8, CheckListGap = 2, ListGap = 8;

    /// Shown faint while an agent button cannot be pressed.
    private const double DisabledOpacity = 0.45;

    private readonly A2uiView view;
    private readonly A2uiKit kit;
    private readonly Dictionary<string, Action<A2uiNode>> updaters = new(StringComparer.Ordinal);
    private readonly Dictionary<string, A2uiTextEntry> texts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> modalTriggers = new(StringComparer.Ordinal);
    private readonly List<ButtonState> buttons = [];
    private bool agentLocked;

    public A2uiControls(A2uiView view, A2uiKit kit)
    {
        this.view = view;
        this.kit = kit;
    }

    public IEnumerable<A2uiTextEntry> Entries => texts.Values;

    public A2uiTextEntry? Text(string nodeId) => texts.TryGetValue(nodeId, out var entry) ? entry : null;

    /// The Modal whose trigger `buttonId` is, if any.
    public string? ModalOf(string buttonId) => modalTriggers.TryGetValue(buttonId, out string? modal) ? modal : null;

    /// The control for `node` and everything under it.
    public FrameworkElement Build(A2uiNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        FrameworkElement built = node.Type switch
        {
            "Text" => Text(node),
            "Image" => Image(node),
            "Icon" => Icon(node),
            "Video" => Media(node, audio: false),
            "AudioPlayer" => Media(node, audio: true),
            "Row" => Row(node),
            "Column" => Column(node),
            "List" => List(node),
            "Card" => Card(node),
            "Tabs" => Tabs(node),
            "Modal" => Modal(node),
            "Divider" => Divider(node),
            "Button" => Button(node),
            "TextField" => TextField(node),
            "CheckBox" => CheckBox(node),
            "ChoicePicker" => ChoicePicker(node),
            "Slider" => Slider(node),
            "DateTimeInput" => DateTimeInput(node),
            "Progress" => Progress(node),
            "ColorSwatch" => Swatch(node),
            _ => new Border(), // a component no catalog defines: the core reports it, nothing is drawn
        };
        if (node.Accessibility is { } a11y)
        {
            if (A2uiJson.AsString(a11y["label"]) is { Length: > 0 } label) AutomationProperties.SetName(built, label);
            if (A2uiJson.AsString(a11y["description"]) is { Length: > 0 } about) AutomationProperties.SetHelpText(built, about);
            if (a11y["hidden"] is { } hidden && A2uiBinding.ToBool(hidden)) built.Visibility = Visibility.Collapsed;
        }
        return built;
    }

    /// Shows `resolved` (a tree of the same shape as the one built) in the controls as they are.
    public void Update(A2uiTree resolved)
    {
        foreach (var node in resolved.Nodes)
            if (updaters.TryGetValue(node.Id, out var update)) update(node);
    }

    /// While the board AI answers, every button that calls an agent takes no presses.
    public void LockAgent(bool locked)
    {
        agentLocked = locked;
        foreach (var button in buttons) SyncEnabled(button);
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

    /// A 24 by 24 icon shape drawn `side` across in `fill`; an empty box of that size when there is no shape.
    internal static Viewbox IconBox(Geometry? shape, double side, Brush fill)
    {
        var path = new Path { Data = shape, Fill = fill };
        var canvas = new Canvas { Width = 24, Height = 24 };
        canvas.Children.Add(path);
        return new Viewbox { Width = side, Height = side, Child = canvas, VerticalAlignment = VerticalAlignment.Center };
    }

    /// The shape an IconBox shows.
    internal static void SetIcon(Viewbox box, Geometry? shape)
    {
        if (box.Child is Canvas canvas && canvas.Children.Count == 1 && canvas.Children[0] is Path path) path.Data = shape;
    }

    private static string? Str(A2uiNode node, string key) => A2uiJson.AsString(node.Props[key]);

    private static double? Num(A2uiNode node, string key) => A2uiJson.TryNumber(node.Props[key], out double n) && double.IsFinite(n) ? n : null;

    private static double Weight(A2uiNode node) => Num(node, "weight") is { } w && w > 0 ? w : 0;

    private void OnUpdate(A2uiNode node, Action<A2uiNode> update) => updaters[node.Id] = update;

    /// A field's or a group's label above it (none when the label is empty).
    private static TextBlock Caption(string? text)
    {
        var caption = Theme.T(Hangul.KeepAll(text ?? ""), LabelSize, Theme.P.TextFaint, Theme.Regular, false);
        caption.TextWrapping = TextWrapping.Wrap;
        caption.Margin = new Thickness(0, 0, 0, 5);
        caption.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        return caption;
    }

    private static void SetCaption(TextBlock caption, string? text)
    {
        caption.Text = Hangul.KeepAll(text ?? "");
        caption.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    /// The line under an input that says what its checks found (red), hidden when they pass.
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

    private static string? Problems(A2uiNode node) => node.Validation.Errors.Count > 0 ? string.Join("\n", node.Validation.Errors) : null;

    /// Words, a heading or bold runs of the simple Markdown a Text may hold ("# " to "### " before a line, "**" round a
    /// run); a tinted TextBlock (a button's) keeps its own size and ink.
    private static void SetText(TextBlock block, string text, bool caption)
    {
        double size = caption ? CaptionSize : BodySize;
        var weight = Theme.Regular;
        string words = text;
        if (!caption && words.StartsWith('#'))
        {
            int level = 0;
            while (level < words.Length && level < 3 && words[level] == '#') level++;
            if (level < words.Length && words[level] == ' ')
            {
                words = words[(level + 1)..];
                size = level switch { 1 => 17, 2 => 15, _ => 13.5 };
                weight = Theme.Semi;
            }
        }
        if (!ReferenceEquals(block.Tag, Tinted))
        {
            block.FontSize = size;
            block.FontWeight = weight;
            block.Foreground = caption ? Theme.P.TextDim : Theme.P.Text;
        }
        block.Inlines.Clear();
        string[] runs = words.Split("**");
        for (int i = 0; i < runs.Length; i++)
        {
            if (runs[i].Length == 0) continue;
            // an odd run sits between a pair of "**"; a last one without its closing pair stays as typed
            bool bold = i % 2 == 1 && i < runs.Length - 1;
            string run = i % 2 == 1 && !bold ? "**" + runs[i] : runs[i];
            block.Inlines.Add(new Run(Hangul.KeepAll(run)) { FontWeight = bold ? Theme.Semi : block.FontWeight });
        }
    }

    /// Marks a TextBlock whose size and ink its button set (SetText leaves them).
    private static readonly object Tinted = new();

    /// Words and icons under `element` drawn in `ink` at `size` (a button's child).
    private static void Tint(DependencyObject element, Brush ink, double size, FontWeight weight)
    {
        switch (element)
        {
            case TextBlock text:
                text.Tag = Tinted;
                text.Foreground = ink;
                text.FontSize = size;
                text.FontWeight = weight;
                foreach (var inline in text.Inlines)
                    if (inline is Run run && run.FontWeight != Theme.Semi) run.FontWeight = weight;
                return;
            case Path path:
                path.Fill = ink;
                return;
        }
        foreach (object child in LogicalTreeHelper.GetChildren(element))
            if (child is DependencyObject next) Tint(next, ink, size, weight);
    }

    private void SyncEnabled(ButtonState button)
    {
        bool on = button.Valid && !(button.CallsAgent && agentLocked);
        button.Face.IsEnabled = on;
        button.Face.Opacity = on ? 1 : DisabledOpacity;
        button.Face.Cursor = on ? Cursors.Hand : Cursors.Arrow;
        ToolTipService.SetShowOnDisabled(button.Face, true);
        button.Face.ToolTip = button.CallsAgent && agentLocked ? Tr("이 보드에서 AI가 답하는 중에는 누를 수 없습니다.", "Not available while the AI answers on this board.") : null;
    }

    /// A button and what decides whether it takes presses: its checks, and the agent lock when it calls an agent.
    private sealed class ButtonState(InvokeBorder face, bool callsAgent)
    {
        public InvokeBorder Face { get; } = face;

        public bool CallsAgent { get; } = callsAgent;

        public bool Valid { get; set; } = true;
    }

    private static JsonArray? Array(A2uiNode node, string key) => node.Props[key] as JsonArray;
}
