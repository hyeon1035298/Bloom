using System;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Bloom.Ui;

/// A style switch reaching what was built once: every open window's elements that draw by the style (IStyled: a
/// SmoothBorder given a Role or Look, a switch, a slider) are restyled in place, in a popup that is open too. What is
/// built anew on each theme change (lists, settings pages) is already in the new style by then; a menu kept closed
/// restyles its card as it opens (MenuCard.Paint).
internal static class Restyles
{
    public static void All()
    {
        if (Application.Current is not { } app) return;
        foreach (Window w in app.Windows) Walk(w);
    }

    /// What an element is drawn for now, the style: who keeps elements out of sight compares it with what it was when they
    /// were last seen.
    public static string Now => UiStyle.Key;

    /// Theme.Changes when a piece last came back (Back, PutBack).
    private static readonly DependencyProperty SeenProperty = DependencyProperty.RegisterAttached("Seen", typeof(int), typeof(Restyles), new PropertyMetadata(0));

    /// `page` is on the screen again, with what was put into it since (`kept`: a view, a column). Where any of them was
    /// not here for a change of the look, which All could not reach, the page is laid out, as Walk finds only what has
    /// been, and walked once.
    public static void Back(FrameworkElement page, params ReadOnlySpan<DependencyObject?> kept)
    {
        if (!page.IsVisible) return; // nothing is laid out there: they are asked about again as it shows
        bool missed = Missed(page);
        foreach (var piece in kept) missed |= piece is not null && Missed(piece);
        if (!missed) return;
        page.UpdateLayout();
        Walk(page);
    }

    /// The same for one control kept off a page and put on it again: its parts are found without laying it out.
    public static void PutBack(Visual piece)
    {
        if (Missed(piece)) Walk(piece);
    }

    private static bool Missed(DependencyObject piece)
    {
        if ((int)piece.GetValue(SeenProperty) == Theme.Changes) return false;
        piece.SetValue(SeenProperty, Theme.Changes);
        return true;
    }

    /// `root` and everything under it.
    public static void Walk(DependencyObject root) => Each(root, static el => (el as IStyled)?.Restyle());

    private static void Each(DependencyObject root, Action<DependencyObject> each)
    {
        each(root);
        if (root is Popup { Child: { } child }) Each(child, each);
        if (root is not Visual and not System.Windows.Media.Media3D.Visual3D) return;
        int n = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < n; i++) Each(VisualTreeHelper.GetChild(root, i), each);
    }
}
