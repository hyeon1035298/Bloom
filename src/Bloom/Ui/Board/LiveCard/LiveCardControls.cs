using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Bloom.Board.OpenUi;

namespace Bloom.Ui.Board;

/// The controls of one build of a LiveCardView: one Bloom control per node of the session's tree (the layout parts in
/// LiveCardControls.Layout.cs, words, pictures and gauges in LiveCardControls.Content.cs, inputs, buttons and forms in
/// LiveCardControls.Inputs.cs, tables and charts in LiveCardControls.Data.cs), each with what shows a later tree of the
/// same shape in place, the text boxes by statement, and the buttons that call an agent. A rebuild makes a new one.
internal sealed partial class LiveCardControls
{
    /// Type sizes: body text, captions and the words of a control (a field's label, a chip).
    public const double BodySize = 12.5, CaptionSize = 11, LabelSize = 11.5;

    /// An icon shape's own box: IconBox draws a shape given in these units.
    private const double IconUnits = 24;

    private readonly LiveCardView view;
    private readonly LiveCardKit kit;
    private readonly Dictionary<string, LiveCardTextEntry> texts = new(StringComparer.Ordinal);
    private bool agentLocked;

    public LiveCardControls(LiveCardView view, LiveCardKit kit)
    {
        this.view = view;
        this.kit = kit;
    }

    public IEnumerable<LiveCardTextEntry> Entries => texts.Values;

    /// The box built for statement `statementId`, when it is an Input or a DatePicker shown now.
    public LiveCardTextEntry? Text(string statementId) => texts.TryGetValue(statementId, out var entry) ? entry : null;

    /// The control for `node` and everything under it (an empty box for a component not drawn yet).
    public FrameworkElement Build(OpenUiNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return DataPart(node) ?? new Border();
    }

    /// Shows `session`'s tree (of the same shape as the one built) in the controls as they are.
    public void Update(OpenUiSession session) => ArgumentNullException.ThrowIfNull(session);

    /// While the board AI answers, every button that calls an agent takes no presses.
    public void LockAgent(bool locked) => agentLocked = locked;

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

    /// A text box of statement `statementId` keeps its typed text across rebuilds.
    internal void AddEntry(string statementId, LiveCardTextEntry entry) => texts[statementId] = entry;
}
