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

    /// `root` and everything under it.
    public static void Walk(DependencyObject root)
    {
        if (root is IStyled s) s.Restyle();
        if (root is Popup { Child: { } child }) Walk(child);
        if (root is not Visual and not System.Windows.Media.Media3D.Visual3D) return;
        int n = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < n; i++) Walk(VisualTreeHelper.GetChild(root, i));
    }
}
