using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows.Media;
using Bloom.Native;
using static Bloom.Ui.DewComposition;

namespace Bloom.Ui;

/// 이슬's glass pieces, drawn in the glass's own window (OwnGlass) with Windows.UI.Composition (DewComposition):
/// under every piece its soft shadows, then the glass clipped to the piece's rounded rectangle (a geometric clip:
/// antialiased, any radius), then over it the frosted fill (and the capsule's raised field), a rim inside (bright at
/// the top) and a dark line outside. Shadows, glass and lines are three layers, so no piece's shadow falls on another
/// piece's glass. The window holding them reaches past the glass window by the shadows' reach (DewReach) and lets
/// every click through (OwnGlass), so the shadow ring and the gaps between pieces never take a click. Any call that
/// fails throws; OwnGlass then ends 이슬's glass for every window.
///
/// A shadow is cast by a visual that draws nothing itself: a sprite with no brush, its shadow cut to the piece's
/// rounded shape by a mask (a picture of that shape kept off the screen). A caster that is drawn (a filled shape in a
/// LayerVisual) stays hidden under the glass on the screen, but Windows' GDI screen capture (BitBlt with CAPTUREBLT,
/// Bloom's ScreenGrab too) draws such a layer's content out of place, and the caster then shows as a block beside the
/// window in screenshots.
internal sealed class DewChrome : IDisposable
{
    private readonly IntPtr c; // ICompositor (OwnGlass's, not owned)
    private readonly IntPtr c2, c4, c5, c6, surfaces; // ICompositor2, 4, 5, 6, ICompositorWithVisualSurface
    private readonly IntPtr root; // IContainerVisual: the window's root
    private readonly IntPtr shadows, glasses, lines; // IVisualCollection of the three layers
    private readonly List<IntPtr> owned = []; // composition objects: closed and released with the chrome
    private readonly List<IntPtr> held = []; // collections and other references: released only
    private readonly List<Piece> pieces = [];
    private IntPtr glass; // ICompositionBrush every piece's glass wears (a reference; OwnGlass's layer owns the brush)
    private DewLook look = DewLook.Dark;
    private bool active = true;
    private (DewShape Shape, Vector2 At)? laid; // the last layout, for a change of look or of being in use

    private sealed class Piece(bool capsule)
    {
        public readonly bool Capsule = capsule;
        public IntPtr Glass, Clip; // ISpriteVisual, its clip's ICompositionRoundedRectangleGeometry
        public readonly List<(IntPtr Caster, IntPtr Shadow)> Shadows = []; // ISpriteVisual with no brush, its IDropShadow
        public IntPtr MaskShapes, MaskShape, MaskSurface; // IShapeVisual off the screen, its ICompositionRoundedRectangleGeometry, the ICompositionVisualSurface picturing it
        public IntPtr Lines; // IShapeVisual
        public IntPtr Fill, Field, Rim, Edge; // ICompositionRoundedRectangleGeometry
        public IntPtr RimShape, EdgeShape; // ICompositionSpriteShape
        public IntPtr FillBrush, FieldBrush, EdgeBrush; // ICompositionColorBrush
        public IntPtr RimTop, RimMid, RimBottom; // ICompositionColorGradientStop
    }

    /// The visual to set as the glass window's root (owned by the chrome).
    public IntPtr Root => root;

    public DewChrome(IntPtr compositor)
    {
        c = compositor;
        try
        {
            // QA: 이슬's glass made to fail, to see the windows fall back (their own fill) and the default style go on
            if (Environment.GetEnvironmentVariable("BLOOM_QA_DEW_BREAK") == "1") throw new InvalidOperationException("QA: dew glass made to fail");
            c2 = Hold(Q(c, IID_ICompositor2));
            c4 = Hold(Q(c, IID_ICompositor4));
            c5 = Hold(Q(c, IID_ICompositor5));
            c6 = Hold(Q(c, IID_ICompositor6));
            surfaces = Hold(Q(c, IID_ICompositorWithVisualSurface));
            root = Own(WinRt.Call(c, 9)); // ICompositor.CreateContainerVisual
            FillParent(root);
            IntPtr top = Children(root);
            shadows = Children(Group(top));
            glasses = Children(Group(top));
            lines = Children(Group(top));
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// The glass (`brush`: any composition brush, the glass effect or a solid colour) and the theme's colours.
    public void Paint(IntPtr brush, DewLook l)
    {
        IntPtr was = glass;
        glass = Q(brush, IID_ICompositionBrush);
        if (was != IntPtr.Zero) Marshal.Release(was);
        bool relayout = look != l;
        look = l;
        foreach (var p in pieces) PaintPiece(p);
        if (relayout && laid is { } at) Layout(at.Shape, at.At);
    }

    /// The window in use (its deep shadow) or not (a lighter one).
    public void SetActive(bool on)
    {
        if (active == on) return;
        active = on;
        foreach (var p in pieces) PaintShadows(p);
        if (laid is { } at) Layout(at.Shape, at.At);
    }

    /// The pieces at the window's size, `at` the glass window's corner inside the under-window.
    public void Layout(DewShape shape, Vector2 at)
    {
        for (int i = 0; i < shape.Pieces.Count; i++)
        {
            if (i < pieces.Count && pieces[i].Capsule != shape.Pieces[i].Capsule) throw new InvalidOperationException("dew pieces changed kind");
            if (i == pieces.Count)
            {
                var made = MakePiece(shape.Pieces[i].Capsule);
                pieces.Add(made);
                PaintPiece(made);
            }
            LayoutPiece(pieces[i], shape.Pieces[i], shape.Scale, at);
        }
        for (int i = shape.Pieces.Count; i < pieces.Count; i++) Show(pieces[i], false);
        laid = (shape, at);
    }

    private Piece MakePiece(bool capsule)
    {
        var p = new Piece(capsule);
        IntPtr mask = Mask(p);
        for (int i = 0; i < DewLook.ShadowSlots; i++)
        {
            IntPtr caster = Own(WinRt.Call(c, 22)); // ICompositor.CreateSpriteVisual: no brush, so nothing of it is drawn but its shadow
            IntPtr shadow = Own(WinRt.Call(c2, 10)); // ICompositor2.CreateDropShadow
            With(mask, IID_ICompositionBrush, b => Put(shadow, 11, b)); // IDropShadow.put_Mask
            IntPtr asShadow = Q(shadow, IID_ICompositionShadow);
            try
            {
                With(caster, IID_ISpriteVisual2, s2 => Put(s2, 7, asShadow)); // put_Shadow
            }
            finally
            {
                Marshal.Release(asShadow);
            }
            Insert(this.shadows, caster);
            p.Shadows.Add((caster, shadow));
        }
        p.Glass = Own(WinRt.Call(c, 22)); // ICompositor.CreateSpriteVisual
        p.Clip = RoundedRect();
        IntPtr geometry = Q(p.Clip, IID_ICompositionGeometry), clip;
        try
        {
            clip = Own(Out(c6, 7, geometry)); // ICompositor6.CreateGeometricClip(geometry)
        }
        finally
        {
            Marshal.Release(geometry);
        }
        IntPtr asClip = Q(clip, IID_ICompositionClip);
        try
        {
            With(p.Glass, IID_IVisual, v => Put(v, 15, asClip)); // IVisual.put_Clip
        }
        finally
        {
            Marshal.Release(asClip);
        }
        Insert(glasses, p.Glass);
        p.Lines = Own(WinRt.Call(c5, 21)); // ICompositor5.CreateShapeVisual
        p.Fill = RoundedRect();
        p.FillBrush = ColorBrush(look.Tint);
        AddShape(p.Lines, p.Fill, p.FillBrush, IntPtr.Zero);
        if (capsule)
        {
            p.Field = RoundedRect();
            p.FieldBrush = ColorBrush(look.Field);
            AddShape(p.Lines, p.Field, p.FieldBrush, IntPtr.Zero);
        }
        p.Rim = RoundedRect();
        p.RimShape = AddShape(p.Lines, p.Rim, IntPtr.Zero, RimBrush(p));
        p.Edge = RoundedRect();
        p.EdgeBrush = ColorBrush(look.Edge);
        p.EdgeShape = AddShape(p.Lines, p.Edge, IntPtr.Zero, p.EdgeBrush);
        Insert(lines, p.Lines);
        return p;
    }

    private void PaintPiece(Piece p)
    {
        if (glass != IntPtr.Zero) Put(p.Glass, 7, glass); // ISpriteVisual.put_Brush
        SetColor(p.FillBrush, look.Tint);
        if (p.FieldBrush != IntPtr.Zero) SetColor(p.FieldBrush, look.Field);
        SetColor(p.EdgeBrush, look.Edge);
        SetColor(p.RimTop, look.RimTop);
        SetColor(p.RimMid, look.RimMid);
        SetColor(p.RimBottom, look.RimBottom);
        PaintShadows(p);
    }

    private void PaintShadows(Piece p)
    {
        var kind = look.Shadows(p.Capsule, active);
        for (int i = 0; i < p.Shadows.Count; i++)
        {
            var s = DewLook.Slot(kind, i);
            // the opacity goes in the colour's alpha: the shadow's own Opacity left a layer's shadow at full strength (measured)
            var col = s.Color;
            col.A = (byte)MathF.Round(255 * s.Opacity);
            ShadowColor(p.Shadows[i].Shadow, col);
            Visible(p.Shadows[i].Caster, s.Opacity > 0);
        }
    }

    private void LayoutPiece(Piece p, GlassPiece g, float scale, Vector2 at)
    {
        Show(p, true);
        var pos = new Vector2(at.X + g.X, at.Y + g.Y);
        var size = new Vector2(g.Width, g.Height);
        float r = g.Radius, line = MathF.Max(1, MathF.Round(scale));
        var kind = look.Shadows(p.Capsule, active);
        SetVisual(p.MaskShapes, Vector2.Zero, size);
        SetRoundedRect(p.MaskShape, Vector2.Zero, size, r);
        Vec2(p.MaskSurface, 11, Vector2.Max(size, Vector2.Zero)); // ICompositionVisualSurface.put_SourceSize
        for (int i = 0; i < p.Shadows.Count; i++)
        {
            var (caster, shadow) = p.Shadows[i];
            var s = DewLook.Slot(kind, i);
            SetVisual(caster, pos, size);
            Float(shadow, 7, s.Blur * DewReach.BlurPerCss * scale); // IDropShadow.put_BlurRadius
            Vec3(shadow, 13, new Vector3(0, s.OffsetY * scale, 0)); // put_Offset
            Visible(caster, s.Opacity > 0);
        }
        SetVisual(p.Glass, pos, size);
        SetRoundedRect(p.Clip, Vector2.Zero, size, r);
        // the lines' visual a little larger than the piece: the outer line lies outside it
        float pad = 2 * line;
        SetVisual(p.Lines, pos - new Vector2(pad), size + new Vector2(2 * pad));
        var inner = new Vector2(pad);
        SetRoundedRect(p.Fill, inner, size, r);
        if (p.Field != IntPtr.Zero) SetRoundedRect(p.Field, inner, size, r);
        SetRoundedRect(p.Rim, inner + new Vector2(line / 2), size - new Vector2(line), r - line / 2);
        SetRoundedRect(p.Edge, inner - new Vector2(line / 2), size + new Vector2(line), r + line / 2);
        Float(p.RimShape, 28, line); // ICompositionSpriteShape.put_StrokeThickness
        Float(p.EdgeShape, 28, line);
    }

    private static void Show(Piece p, bool on)
    {
        foreach (var (caster, _) in p.Shadows) Visible(caster, on);
        Visible(p.Glass, on);
        Visible(p.Lines, on);
    }

    // ── composition objects ─────────────────────────────────────────────────────────────────────

    private IntPtr Own(IntPtr p)
    {
        owned.Add(p);
        return p;
    }

    private IntPtr Hold(IntPtr p)
    {
        held.Add(p);
        return p;
    }

    /// A container under `parent` (an IVisualCollection), the parent's size.
    private IntPtr Group(IntPtr parent)
    {
        IntPtr v = Own(WinRt.Call(c, 9)); // ICompositor.CreateContainerVisual
        FillParent(v);
        Insert(parent, v);
        return v;
    }

    /// IContainerVisual.get_Children of any container (a LayerVisual too).
    private IntPtr Children(IntPtr container)
    {
        IntPtr cv = Q(container, IID_IContainerVisual);
        try
        {
            return Hold(WinRt.Call(cv, 6));
        }
        finally
        {
            Marshal.Release(cv);
        }
    }

    private static void Insert(IntPtr collection, IntPtr visual) => With(visual, IID_IVisual, v => Put(collection, 9, v)); // IVisualCollection.InsertAtTop

    private IntPtr RoundedRect() => Own(WinRt.Call(c5, 20)); // ICompositor5.CreateRoundedRectangleGeometry

    private IntPtr ColorBrush(Color color) => Own(SolidBrush(c, color));

    /// The brush a piece's shadows are cut by (an ICompositionSurfaceBrush): the piece's rounded shape, filled, drawn
    /// by a shape visual that is in no window and pictured by a visual surface. LayoutPiece sizes the three.
    private IntPtr Mask(Piece p)
    {
        p.MaskShapes = Own(WinRt.Call(c5, 21)); // ICompositor5.CreateShapeVisual
        p.MaskShape = RoundedRect();
        AddShape(p.MaskShapes, p.MaskShape, ColorBrush(Colors.Black), IntPtr.Zero); // only its alpha counts
        p.MaskSurface = Own(WinRt.Call(surfaces, 6)); // ICompositorWithVisualSurface.CreateVisualSurface
        With(p.MaskShapes, IID_IVisual, v => Put(p.MaskSurface, 7, v)); // put_SourceVisual
        IntPtr surface = Q(p.MaskSurface, IID_ICompositionSurface);
        try
        {
            return Own(Out(c, 24, surface)); // ICompositor.CreateSurfaceBrush(surface)
        }
        finally
        {
            Marshal.Release(surface);
        }
    }

    /// The rim's brush: top to bottom, bright at the top, through RimMidAt, faint at the bottom.
    private IntPtr RimBrush(Piece p)
    {
        IntPtr brush = Own(WinRt.Call(c4, 8)); // ICompositor4.CreateLinearGradientBrush
        Vec2(brush, 9, Vector2.Zero); // put_StartPoint
        Vec2(brush, 7, Vector2.UnitY); // put_EndPoint
        IntPtr gradient = Q(brush, IID_ICompositionGradientBrush), stops = IntPtr.Zero;
        try
        {
            IntPtr collection = WinRt.Call(gradient, 10); // get_ColorStops
            try
            {
                stops = Q(collection, IID_IVectorOfColorGradientStop);
            }
            finally
            {
                Marshal.Release(collection);
            }
            p.RimTop = Stop(stops, 0, look.RimTop);
            p.RimMid = Stop(stops, DewLook.RimMidAt, look.RimMid);
            p.RimBottom = Stop(stops, 1, look.RimBottom);
        }
        finally
        {
            if (stops != IntPtr.Zero) Marshal.Release(stops);
            Marshal.Release(gradient);
        }
        return brush;
    }

    private IntPtr Stop(IntPtr stops, float offset, Color color)
    {
        IntPtr stop = Own(GradientStop(c4, offset, color));
        Put(stops, 13, stop); // IVector.Append
        return stop;
    }

    /// A sprite shape of `geometry` filled and/or stroked (a zero brush: none), added to the shape visual.
    private IntPtr AddShape(IntPtr shapeVisual, IntPtr geometry, IntPtr fill, IntPtr stroke)
    {
        IntPtr g = Q(geometry, IID_ICompositionGeometry), shape;
        try
        {
            shape = Own(Out(c5, 23, g)); // ICompositor5.CreateSpriteShape(geometry)
        }
        finally
        {
            Marshal.Release(g);
        }
        if (fill != IntPtr.Zero) With(fill, IID_ICompositionBrush, b => Put(shape, 7, b)); // put_FillBrush
        if (stroke != IntPtr.Zero) With(stroke, IID_ICompositionBrush, b => Put(shape, 13, b)); // put_StrokeBrush
        IntPtr list = WinRt.Call(shapeVisual, 6); // IShapeVisual.get_Shapes: IVector<CompositionShape>
        try
        {
            With(shape, IID_ICompositionShape, s => Put(list, 13, s)); // IVector.Append
        }
        finally
        {
            Marshal.Release(list);
        }
        return shape;
    }

    public void Dispose()
    {
        for (int i = owned.Count - 1; i >= 0; i--)
        {
            IntPtr p = owned[i];
            OwnGlass.Close(ref p);
        }
        owned.Clear();
        if (glass != IntPtr.Zero) Marshal.Release(glass);
        glass = IntPtr.Zero;
        foreach (var p in held) Marshal.Release(p);
        held.Clear();
        pieces.Clear();
        laid = null;
    }
}
