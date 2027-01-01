using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows.Media;
using Bloom.Native;
using static Bloom.Ui.CompositionCalls;

namespace Bloom.Ui;

/// The glass's one sheet, drawn in the glass's own window (OwnGlass) with Windows.UI.Composition (CompositionCalls): its
/// soft shadows, then the blurred screen clipped to the window's rounded rectangle (a geometric clip: antialiased, any
/// radius), then over it the tint and the rim just inside its edge. The window holding it reaches past the glass window by
/// the shadows' reach (ShadowReach) and lets every click through (OwnGlass), so the shadow ring never takes a click. Any
/// call that fails throws; OwnGlass then ends the glass for every window.
///
/// A shadow is cast by a visual that draws nothing itself: a sprite with no brush, its shadow cut to the sheet's
/// rounded shape by a mask (a picture of that shape kept off the screen). A caster that is drawn (a filled shape in a
/// LayerVisual) stays hidden under the glass on the screen, but Windows' GDI screen capture (BitBlt with CAPTUREBLT,
/// Bloom's ScreenGrab too) draws such a layer's content out of place, and the caster then shows as a block beside the
/// window in screenshots.
internal sealed class GlassSheet : IDisposable
{
    private readonly IntPtr c; // ICompositor (OwnGlass's, not owned)
    private readonly IntPtr c2, c4, c5, c6, surfaces; // ICompositor2, 4, 5, 6, ICompositorWithVisualSurface
    private readonly IntPtr root; // IContainerVisual: the window's root
    private readonly List<IntPtr> owned = []; // composition objects: closed and released with the chrome
    private readonly List<IntPtr> held = []; // collections and other references: released only

    private readonly IntPtr casters; // IContainerVisual of the shadows
    private IntPtr around; // the ICompositionGeometricClip on it, where the sheet is seen through (Surround); zero without one
    private readonly List<(IntPtr Caster, IntPtr Shadow)> shadows = []; // ISpriteVisual with no brush, its IDropShadow
    private readonly IntPtr maskShapes, maskShape, maskSurface; // IShapeVisual off the screen, its ICompositionRoundedRectangleGeometry, the ICompositionVisualSurface picturing it
    private readonly IntPtr sheet, clip; // ISpriteVisual, its clip's ICompositionRoundedRectangleGeometry
    private readonly IntPtr lines; // IShapeVisual
    private readonly IntPtr fill, rim; // ICompositionRoundedRectangleGeometry
    private readonly IntPtr rimShape; // ICompositionSpriteShape
    private readonly IntPtr rimBrush; // ICompositionLinearGradientBrush
    private readonly IntPtr tint; // ICompositionLinearGradientBrush
    private readonly IntPtr[] tintStops;
    private readonly IntPtr[] rimStops; // ICompositionColorGradientStop, top to bottom

    private GlassLook look = GlassLook.Window(dark: true);
    private bool active = true;
    private (SheetShape Shape, Vector2 At)? laid; // the last layout, for a change of look or of being in use

    /// The visual to set as the glass window's root (owned by the chrome).
    public IntPtr Root => root;

    public GlassSheet(IntPtr compositor)
    {
        c = compositor;
        try
        {
            // QA: the glass made to fail, to see the windows fall back to their own fill
            if (Environment.GetEnvironmentVariable("BLOOM_QA_GLASS_BREAK") == "1") throw new InvalidOperationException("QA: the glass made to fail");
            c2 = Hold(Q(c, IID_ICompositor2));
            c4 = Hold(Q(c, IID_ICompositor4));
            c5 = Hold(Q(c, IID_ICompositor5));
            c6 = Hold(Q(c, IID_ICompositor6));
            surfaces = Hold(Q(c, IID_ICompositorWithVisualSurface));
            root = Own(WinRt.Call(c, 9)); // ICompositor.CreateContainerVisual
            FillParent(root);
            IntPtr top = Children(root);

            maskShapes = Own(WinRt.Call(c5, 21)); // ICompositor5.CreateShapeVisual
            maskShape = RoundedRect();
            AddShape(maskShapes, maskShape, ColorBrush(Colors.Black), IntPtr.Zero); // only its alpha counts
            maskSurface = Own(WinRt.Call(surfaces, 6)); // ICompositorWithVisualSurface.CreateVisualSurface
            IntPtr mask = Mask();
            casters = Own(WinRt.Call(c, 9)); // ICompositor.CreateContainerVisual
            FillParent(casters);
            Insert(top, casters);
            IntPtr under = Children(casters);
            for (int i = 0; i < GlassLook.ShadowSlots; i++) shadows.Add(Shadow(under, mask));

            (sheet, clip) = Clipped(top);
            lines = Own(WinRt.Call(c5, 21)); // ICompositor5.CreateShapeVisual
            fill = RoundedRect();
            (tint, tintStops) = Gradient([new(0, look.Tint), new(1, look.Tint)]);
            AddShape(lines, fill, tint, IntPtr.Zero);
            rim = RoundedRect();
            (rimBrush, rimStops) = Gradient(look.Rim);
            rimShape = AddShape(lines, rim, IntPtr.Zero, rimBrush);
            Insert(top, lines);
            PaintLook();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// The glass (`brush`: any composition brush, the glass effect or a solid colour) and its look.
    public void Paint(IntPtr brush, GlassLook l)
    {
        With(brush, IID_ICompositionBrush, b => Put(sheet, 7, b)); // ISpriteVisual.put_Brush: it keeps its own reference
        if (ReferenceEquals(look, l)) return;
        look = l;
        PaintLook();
        if (laid is not { } at) return;
        LayShadows(at.Shape, at.At);
        Surround(at.Shape, at.At);
    }

    /// The window in use (its deep shadow) or not (a lighter one).
    public void SetActive(bool on)
    {
        if (active == on) return;
        active = on;
        PaintShadows();
        if (laid is { } at) LayShadows(at.Shape, at.At);
    }

    /// The sheet at the window's size, `at` its corner inside the under-window. What stays as it was is not touched: a
    /// window that only moves lays nothing out again.
    public void Layout(SheetShape s, Vector2 at)
    {
        if (laid == (s, at)) return;
        var size = new Vector2(s.Width, s.Height);
        float r = s.Radius, line = GlassLook.LineWidth(s.Scale);
        SetVisual(maskShapes, Vector2.Zero, size);
        SetRoundedRect(maskShape, Vector2.Zero, size, r);
        Vec2(maskSurface, 11, Vector2.Max(size, Vector2.Zero)); // ICompositionVisualSurface.put_SourceSize
        LayShadows(s, at);
        Surround(s, at);
        SetVisual(sheet, at, size);
        SetRoundedRect(clip, Vector2.Zero, size, r);
        SetVisual(lines, at, size);
        SetRoundedRect(fill, Vector2.Zero, size, r);
        SetRoundedRect(rim, new Vector2(line / 2), size - new Vector2(line), r - line / 2);
        Float(rimShape, 28, line); // ICompositionSpriteShape.put_StrokeThickness
        laid = (s, at);
    }

    private void PaintLook()
    {
        Opacity(sheet, look.Haze);
        var ends = look.TintEnds;
        Vec2(tint, 9, At(look.RimFrom));
        Vec2(tint, 7, At(look.RimTo));
        SetColor(tintStops[0], ends.Top);
        SetColor(tintStops[1], ends.Bottom);
        Vec2(rimBrush, 9, At(look.RimFrom)); // put_StartPoint
        Vec2(rimBrush, 7, At(look.RimTo)); // put_EndPoint
        for (int i = 0; i < rimStops.Length; i++)
        {
            Float(rimStops[i], 9, look.Rim[i].At); // ICompositionColorGradientStop.put_Offset
            SetColor(rimStops[i], look.Rim[i].Color);
        }
        PaintShadows();
    }

    private static Vector2 At(System.Windows.Point part) => new((float)part.X, (float)part.Y);

    /// The shadows kept out from under the sheet once the screen is seen through it (GlassLook.Haze), which they would
    /// darken there.
    private void Surround(SheetShape s, Vector2 at)
    {
        IntPtr next = IntPtr.Zero;
        if (look.Haze < 1)
        {
            IntPtr path = SheetSurround.Path(at, new Vector2(s.Width, s.Height), s.Radius), shape = IntPtr.Zero;
            try
            {
                shape = Out(c5, 17, path); // ICompositor5.CreatePathGeometry(path)
                With(shape, IID_ICompositionGeometry, g => next = Out(c6, 7, g)); // ICompositor6.CreateGeometricClip(geometry)
            }
            finally
            {
                if (shape != IntPtr.Zero) Marshal.Release(shape);
                Marshal.Release(path);
            }
        }
        else if (around == IntPtr.Zero) return;
        IntPtr old = around;
        around = next;
        ClipTo(casters, next);
        OwnGlass.Close(ref old);
    }

    private void PaintShadows()
    {
        var kind = look.Shadows(active);
        for (int i = 0; i < shadows.Count; i++)
        {
            var s = GlassLook.Slot(kind, i);
            // the opacity goes in the colour's alpha: the shadow's own Opacity left a layer's shadow at full strength
            // (measured)
            var col = s.Color;
            col.A = (byte)MathF.Round(255 * s.Opacity);
            ShadowColor(shadows[i].Shadow, col);
            Visible(shadows[i].Caster, s.Opacity > 0);
        }
    }

    private void LayShadows(SheetShape shape, Vector2 at)
    {
        var kind = look.Shadows(active);
        for (int i = 0; i < shadows.Count; i++)
        {
            var (caster, shadow) = shadows[i];
            var s = GlassLook.Slot(kind, i);
            // the spread sizes the caster, whose mask stretches with it
            var grown = new Vector2(s.Spread * shape.Scale);
            SetVisual(caster, at - grown, new Vector2(shape.Width, shape.Height) + 2 * grown);
            Float(shadow, 7, s.Blur * ShadowReach.BlurPerCss * shape.Scale); // IDropShadow.put_BlurRadius
            Vec3(shadow, 13, new Vector3(0, s.OffsetY * shape.Scale, 0)); // put_Offset
        }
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

    /// A shadow of the sheet's shape (`mask`) under everything put into `into` after it.
    private (IntPtr Caster, IntPtr Shadow) Shadow(IntPtr into, IntPtr mask)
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
        Insert(into, caster);
        return (caster, shadow);
    }

    /// A sprite clipped to a rounded rectangle (its geometry handed back, to size with it), put on top in `into`.
    private (IntPtr Sprite, IntPtr Clip) Clipped(IntPtr into)
    {
        IntPtr sprite = Own(WinRt.Call(c, 22)); // ICompositor.CreateSpriteVisual
        IntPtr shape = RoundedRect();
        IntPtr geometry = Q(shape, IID_ICompositionGeometry), cut;
        try
        {
            cut = Own(Out(c6, 7, geometry)); // ICompositor6.CreateGeometricClip(geometry)
        }
        finally
        {
            Marshal.Release(geometry);
        }
        ClipTo(sprite, cut);
        Insert(into, sprite);
        return (sprite, shape);
    }

    /// The brush the shadows are cut by (an ICompositionSurfaceBrush): the sheet's rounded shape, filled, drawn by a
    /// shape visual that is in no window and pictured by a visual surface, stretched over whatever casts with it.
    private IntPtr Mask()
    {
        With(maskShapes, IID_IVisual, v => Put(maskSurface, 7, v)); // put_SourceVisual
        IntPtr surface = Q(maskSurface, IID_ICompositionSurface);
        try
        {
            IntPtr brush = Own(Out(c, 24, surface)); // ICompositor.CreateSurfaceBrush(surface)
            SetInt(brush, 11, 1); // ICompositionSurfaceBrush.put_Stretch: Fill
            return brush;
        }
        finally
        {
            Marshal.Release(surface);
        }
    }

    /// A gradient through `stops`, along the line PaintLook gives it, and its stops to recolour.
    private (IntPtr Brush, IntPtr[] Stops) Gradient(GlassStop[] stops)
    {
        IntPtr brush = Own(WinRt.Call(c4, 8)); // ICompositor4.CreateLinearGradientBrush
        IntPtr gradient = Q(brush, IID_ICompositionGradientBrush), list = IntPtr.Zero;
        var made = new IntPtr[stops.Length];
        try
        {
            IntPtr collection = WinRt.Call(gradient, 10); // get_ColorStops
            try
            {
                list = Q(collection, IID_IVectorOfColorGradientStop);
            }
            finally
            {
                Marshal.Release(collection);
            }
            for (int i = 0; i < stops.Length; i++)
            {
                made[i] = Own(GradientStop(c4, stops[i].At, stops[i].Color));
                Put(list, 13, made[i]); // IVector.Append
            }
        }
        finally
        {
            if (list != IntPtr.Zero) Marshal.Release(list);
            Marshal.Release(gradient);
        }
        return (brush, made);
    }

    /// A sprite shape of `geometry` filled and/or stroked (a zero brush: none), added to the shape visual.
    private IntPtr AddShape(IntPtr shapeVisual, IntPtr geometry, IntPtr fillWith, IntPtr stroke)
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
        if (fillWith != IntPtr.Zero) With(fillWith, IID_ICompositionBrush, b => Put(shape, 7, b)); // put_FillBrush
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
        OwnGlass.Close(ref around);
        for (int i = owned.Count - 1; i >= 0; i--)
        {
            IntPtr p = owned[i];
            OwnGlass.Close(ref p);
        }
        owned.Clear();
        foreach (var p in held) Marshal.Release(p);
        held.Clear();
        shadows.Clear();
        laid = null;
    }
}
