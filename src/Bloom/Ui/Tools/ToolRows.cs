using System;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// The same thin scroller as the other tools, with only the rows in and near the view made into controls.
/// Scrolling by pixels lets a one-line song sit next to a two-line one without snapping to either height.
internal sealed class ToolRows<T> : ItemsControl
{
    private readonly Func<T, FrameworkElement> row;

    public ToolRows(Thickness inset, Func<T, FrameworkElement> row)
    {
        this.row = row;
        Padding = inset;
        Focusable = false;
        var scroll = new FrameworkElementFactory(typeof(ScrollViewer));
        scroll.SetValue(TemplateProperty, Launcher.ThinScroll());
        scroll.SetValue(FocusableProperty, false);
        scroll.SetValue(ScrollViewer.CanContentScrollProperty, true);
        scroll.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
        scroll.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
        var presenter = new FrameworkElementFactory(typeof(ItemsPresenter));
        presenter.SetValue(MarginProperty, new TemplateBindingExtension(PaddingProperty));
        scroll.AppendChild(presenter);
        Template = new ControlTemplate(typeof(ItemsControl)) { VisualTree = scroll };
        ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel)));
        VirtualizingPanel.SetScrollUnit(this, ScrollUnit.Pixel);
    }

    protected override DependencyObject GetContainerForItemOverride() => new Border();

    protected override void PrepareContainerForItemOverride(DependencyObject element, object item)
    {
        if (element != item) ((Border)element).Child = row((T)item);
    }
}
