using System;
using System.Windows;
using System.Windows.Controls;
using Bloom.Lab;

namespace Bloom.Ui;

/// The result of a Extract Taste: colour, font and type-scale cards in a column at the left, the canvas preview and the rules at
/// the right. A card with nothing to show (the AI named no fonts) is left out.
internal sealed class TasteResultView : Grid
{
    private const double Gap = 12, LeftShare = 9, RightShare = 11;

    public TasteResultView(TasteSummary summary, string? previewPng, Action<string> copy, Action open)
    {
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LeftShare, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Gap) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(RightShare, GridUnitType.Star) });
        var left = new StackPanel();
        if (summary.Colors.Count > 0) Add(left, TasteColorsCard.Make(summary, copy));
        if (summary.Fonts.Count > 0) Add(left, TasteFontsCard.Make(summary));
        if (summary.Scale.Count > 0) Add(left, TasteScaleCard.Make(summary));
        var right = new StackPanel();
        Add(right, TastePreviewCard.Make(previewPng, open));
        if (summary.Rules.Count > 0 || summary.Feels.Length > 0 || summary.Avoid.Length > 0) Add(right, TasteRulesCard.Make(summary));
        Grid.SetColumn(right, 2);
        Children.Add(left);
        Children.Add(right);
    }

    private static void Add(StackPanel column, TasteCard card)
    {
        card.Margin = new Thickness(0, column.Children.Count > 0 ? Gap : 0, 0, 0);
        column.Children.Add(card);
    }
}
