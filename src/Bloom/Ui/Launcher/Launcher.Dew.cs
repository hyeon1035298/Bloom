using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Bloom.Ui;

/// The launcher in 이슬: the search line is a capsule of its own (44 tall, the launcher's width) and the results with
/// the footer a panel 8 below it: two glass pieces of the one window (DewGlass), so focus, keys, dragging, sizing and
/// the attached tools work as before, and the window keeps the size the default style gives it. The working line's
/// sweep runs along the capsule's bottom edge, between its round ends. The style switches back and forth while the
/// launcher is open (ApplyTheme lays it out again).
internal sealed partial class Launcher
{
    /// The default style's search line and the rule under it (dip).
    private const double BarHeight = 60, RuleHeight = 1;

    /// 이슬's search capsule and the gap under it (dip): the frame's float launcher.
    public const double DewCapsuleHeight = 44, DewGap = 8;

    // the rule under the search line, with the working line's sweep over it
    private readonly Grid searchLine = new();
    private readonly SmoothBorder searchRule = new() { Background = Theme.P.Line };

    // the pieces' own surfaces: clear over the glass, the solid colour inside the rim when no glass could be made
    private SmoothBorder? dewCapsule, dewPanel;
    private bool dewLaid;

    /// The rows laid out for 이슬 (`on`) or back as the default style built them. The glass is made anew for the other
    /// pieces (one for the default style, the capsule and the panel for 이슬).
    private void LayDew(bool on)
    {
        if (Handle != IntPtr.Zero) DewGlass.Leave(Handle);
        dewLaid = on;
        layout.RowDefinitions[0].Height = new GridLength(on ? DewCapsuleHeight : BarHeight);
        layout.RowDefinitions[1].Height = new GridLength(on ? DewGap : RuleHeight);
        searchRule.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        Grid.SetRow(searchLine, on ? 0 : 1);
        searchLine.VerticalAlignment = on ? VerticalAlignment.Bottom : VerticalAlignment.Stretch;
        searchLine.Height = on ? work.Height : double.NaN;
        searchLine.Margin = on ? new Thickness(DewCapsuleHeight / 2, 0, DewCapsuleHeight / 2, 0) : new Thickness();
        ThinThumb.Panel(scroll, on); // the list starts at the panel's top corner
        if (on)
        {
            dewCapsule = new SmoothBorder { IsHitTestVisible = false };
            dewPanel = new SmoothBorder { IsHitTestVisible = false };
            Grid.SetRow(dewPanel, 2);
            Grid.SetRowSpan(dewPanel, 3);
            layout.Children.Insert(0, dewPanel);
            layout.Children.Insert(0, dewCapsule);
            return;
        }
        layout.Children.Remove(dewCapsule);
        layout.Children.Remove(dewPanel);
        dewCapsule = dewPanel = null;
    }

    /// The theme: the glass's own window draws the pieces (이슬's two, the default style's one: the whole window); the
    /// window paints them itself when it can't (no glass could be made) or when only WPF draws it (QA pictures).
    private void PaintGlass()
    {
        var fill = !Capturing && Handle != IntPtr.Zero ? DewGlass.Apply(this, Theme.P.Dark, Theme.Acrylic, dewLaid ? DewPieces : WholePiece) : DewFill.Solid;
        if (!dewLaid)
        {
            DewPaint.Piece(frame, fill, Radii.GlassWindow);
            return;
        }
        DewPaint.Bare(frame);
        frame.Background = Brushes.Transparent;
        DewPaint.Piece(dewCapsule!, fill, DewCapsuleHeight / 2);
        DewPaint.Piece(dewPanel!, fill, Radii.DewWindow);
    }

    /// The two pieces of a window `w` × `h` px: the capsule on top, the panel below the gap.
    private DewShape DewPieces(int w, int h, bool zoomed) => Pieces(w, h, DewGlass.Scale(Handle));

    /// The default style's one piece: the whole window.
    private DewShape WholePiece(int w, int h, bool zoomed) => DewGlass.Whole(Handle, w, h, zoomed);

    /// The capsule (round ends: half its height) and the panel (이슬's window radius) at `scale`, rounded to whole
    /// pixels as WPF lays the rows out.
    public static DewShape Pieces(int w, int h, float scale)
    {
        float capsule = MathF.Round((float)DewCapsuleHeight * scale), top = MathF.Round((float)(DewCapsuleHeight + DewGap) * scale);
        return new DewShape([new GlassPiece(0, 0, w, capsule, capsule / 2, Capsule: true), new GlassPiece(0, top, w, MathF.Max(0, h - top), (float)Radii.DewWindow * scale)], scale);
    }

    /// QA: where a click test asks what is under the pointer, in screen pixels: the gap's middle, 30 px under the
    /// panel (its shadow), 2 px inside the capsule's corner (outside its curve), the panel's middle, the capsule's middle.
    public (string Name, int X, int Y)[] DewProbesForQa()
    {
        if (!dewLaid || !Native.Win32.GetWindowRect(Handle, out var r)) return [];
        var shape = DewPieces(r.Right - r.Left, r.Bottom - r.Top, false);
        var (cap, panel) = (shape.Pieces[0], shape.Pieces[1]);
        int cx = r.Left + (int)(cap.X + cap.Width / 2);
        return
        [
            ("gap", cx, r.Top + (int)((cap.Y + cap.Height + panel.Y) / 2)),
            ("shadow", cx, r.Top + (int)(panel.Y + panel.Height) + 30),
            ("corner", r.Left + (int)cap.X + 2, r.Top + (int)cap.Y + 2),
            ("panel", cx, r.Top + (int)(panel.Y + panel.Height / 2)),
            ("capsule", cx, r.Top + (int)(cap.Y + cap.Height / 2)),
        ];
    }
}
