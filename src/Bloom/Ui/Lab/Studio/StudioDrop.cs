using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Bloom.Ui;

/// The place on an empty canvas a new job's file is dropped on: what to drop, that a copied one can be pasted, 파일
/// 고르기, and `extra` under it (Extract Taste's address). It lights while files it takes are over it.
internal sealed class StudioDrop : Grid
{
    private const double Wide = 430, Least = 300, KeyHeight = ActionButton.StepHeight;

    private readonly SmoothBorder ground = new() { Background = Brushes.Transparent, Role = () => Radii.Card };

    /// `fits`/`take` as LabDrop.Wire has them; `pick` opens the file picker.
    public StudioDrop(char glyph, string title, string line, Func<IReadOnlyList<string>, bool> fits, Func<IReadOnlyList<string>, bool> take, Action pick, FrameworkElement? extra = null)
    {
        MaxWidth = Wide;
        MinHeight = Least;
        Margin = new Thickness(20);
        VerticalAlignment = VerticalAlignment.Center;
        Children.Add(ground);
        Children.Add(new StudioDashes());
        var col = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24) };
        var mark = Theme.Glyph(glyph, 28, Theme.P.TextDim);
        mark.HorizontalAlignment = HorizontalAlignment.Center;
        col.Children.Add(mark);
        var head = Centred(title, 16, Theme.P.Text, Theme.Semi);
        head.Margin = new Thickness(0, 18, 0, 0);
        col.Children.Add(head);
        var how = Centred(line, 13, Theme.P.TextDim, Theme.Regular);
        how.Margin = new Thickness(0, 5, 0, 18);
        col.Children.Add(how);
        var key = StudioLook.Button(StudioLook.OpenFileGlyph, Tr("파일 고르기", "Choose file"), pick, KeyHeight);
        key.HorizontalAlignment = HorizontalAlignment.Center;
        key.Padding = new Thickness(16, 0, 16, 0);
        col.Children.Add(key);
        if (extra is not null) col.Children.Add(extra);
        Children.Add(col);
        LabDrop.Wire(this, fits, take, lit => ground.Background = lit ? Theme.P.Hover : Brushes.Transparent);
    }

    /// How a copied picture gets here.
    public static string Paste => Tr("복사한 이미지는 Ctrl V로 붙여넣기", "Paste a copied picture with Ctrl V");

    private static TextBlock Centred(string text, double size, Brush ink, FontWeight weight)
    {
        var t = Theme.T(Core.Hangul.KeepAll(text), size, ink, weight, false);
        t.TextWrapping = TextWrapping.Wrap;
        t.TextAlignment = TextAlignment.Center;
        t.HorizontalAlignment = HorizontalAlignment.Center;
        return t;
    }
}
