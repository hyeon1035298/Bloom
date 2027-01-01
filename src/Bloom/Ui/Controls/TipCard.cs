using System;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using Bloom.Core;

namespace Bloom.Ui;

/// Keep WPF's ToolTip and its placement, keyboard and capture handling. Only its contents change.
/// The palette and zoom stay live on the instance, out of the sealed style.
internal sealed partial class TipCard : SmoothBorder
{
    static TipCard()
    {
        const int first = 1000, next = 100;
        foreach (var type in new[] { typeof(FrameworkElement), typeof(FrameworkContentElement) })
        {
            ToolTipService.InitialShowDelayProperty.OverrideMetadata(type, new FrameworkPropertyMetadata(first));
            ToolTipService.BetweenShowDelayProperty.OverrideMetadata(type, new FrameworkPropertyMetadata(next));
        }
    }

    public TipCard()
    {
        BorderThickness = new Thickness(1);
        Padding = new Thickness(10, 5, 10, 6);
        Radii.Fit(this, singleHeight: 28);
        LayoutTransform = Theme.Zoom;
        Look = b =>
        {
            FloatCard.Toast(b);
            b.LiftSoft(GlassLook.Window(Theme.P.Dark).Notice);
            b.Margin = new Thickness(FloatCard.Extra(0) * Theme.Scale);
        };
        TextElement.SetForeground(this, Theme.P.Text);
        TextElement.SetFontFamily(this, Theme.Sans);
        TextElement.SetFontWeight(this, Theme.Regular);
        TextElement.SetFontSize(this, TextSize.Aside);
    }

    public static Style Make()
    {
        var card = new FrameworkElementFactory(typeof(TipCard));
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(ContentPresenter.ContentSourceProperty, "Content");
        card.AppendChild(content);
        var template = new ControlTemplate(typeof(ToolTip)) { VisualTree = card };

        // Only plain strings need a wrapping template. An element supplied as a tooltip stays intact.
        var words = new FrameworkElementFactory(typeof(TextBlock));
        words.SetBinding(TextBlock.TextProperty, new Binding { Converter = new WholeWords() });
        words.SetValue(MaxWidthProperty, 320.0);
        words.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
        words.SetValue(TextBlock.LineStackingStrategyProperty, LineStackingStrategy.BlockLineHeight);
        words.SetValue(TextBlock.LineHeightProperty, 18.0);
        template.Resources[new DataTemplateKey(typeof(string))] = new DataTemplate(typeof(string)) { VisualTree = words };
        var style = new Style(typeof(ToolTip));
        style.Setters.Add(new Setter(ToolTipService.HasDropShadowProperty, false));
        style.Setters.Add(new Setter(Control.TemplateProperty, template));
        return style;
    }

    /// A Korean word or a key combination (Ctrl+M) that does not fit goes to the next line whole.
    private sealed partial class WholeWords : IValueConverter
    {
        [GeneratedRegex(@"(?<=\S)\+(?=\S)")]
        private static partial Regex InsideKeys();

        public object? Convert(object? value, Type target, object? parameter, CultureInfo culture) =>
            value is string words ? InsideKeys().Replace(Hangul.KeepAll(words), "\u2060+\u2060") : value;

        public object ConvertBack(object? value, Type target, object? parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
