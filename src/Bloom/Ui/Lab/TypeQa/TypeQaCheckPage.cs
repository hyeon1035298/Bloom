using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Lab;

namespace Bloom.Ui;

/// Type QA's right column over one check of the report: its full title and verdict, its sentence, the rows of its table
/// that need a look as the report writes them, and its pictures, each opened full size by a press.
internal static class TypeQaCheckPage
{
    /// Table rows shown; the full table is in the report.
    private const int MaxRows = 4;

    private const int DecodeWidth = 460;

    public static void Show(StudioProps page, ILabHost host, TypeQaFinding f)
    {
        page.Clear().Title(TypeQaCheckName.Short(f), TypeQaVerdict.Name(f.Verdict));
        page.Section(null, null, Theme.T(f.Title, TextSize.Row, Theme.P.Text, Theme.Semi).Wrapped(), StudioProps.Selectable(f.Summary));
        if (f.Verdict is not (TypeQaVerdict.Pass or TypeQaVerdict.Measured) && f.Open().ToList() is { Count: > 0 } rows)
        {
            var lines = rows.Take(MaxRows).Select(row => (UIElement)Row(string.Join(", ", row
                .Where(c => c.Key != TypeQaFinding.VerdictColumn && c.Value.Length > 0 && c.Value != "—")
                .Select(c => $"{c.Key} {c.Value}")))).ToList();
            if (rows.Count > MaxRows) lines.Add(StudioProps.Words(Tr($"외 {rows.Count - MaxRows}줄, 보고서에 있음", $"{rows.Count - MaxRows} more rows in the report"), faint: true));
            page.Section(Tr("확인할 곳", "To look at"), null, [.. lines]);
        }
        var pictures = f.Evidence.Select(e => Picture(e, host)).OfType<UIElement>().ToArray();
        if (pictures.Length > 0) page.Section(Tr("근거 이미지", "Evidence"), null, pictures);
    }

    /// A check the picture or font had nothing for.
    public static void ShowSkipped(StudioProps page, string check, string title, string reason) => page
        .Clear()
        .Title(TypeQaCheckName.Short(check, title), Tr("적용 안 함", "Not applied"))
        .Section(null, null, Theme.T(title, TextSize.Row, Theme.P.Text, Theme.Semi).Wrapped(), StudioProps.Selectable(reason));

    private static TextBlock Wrapped(this TextBlock t)
    {
        t.TextWrapping = TextWrapping.Wrap;
        t.Margin = new Thickness(0, 2, 0, 6);
        return t;
    }

    private static TextBlock Row(string text)
    {
        var t = StudioProps.Words(text);
        t.Margin = new Thickness(0, 0, 0, 7);
        return t;
    }

    private static UIElement? Picture(TypeQaEvidence e, ILabHost host)
    {
        if (PictureFiles.Load(e.Path, DecodeWidth) is not { } picture) return null;
        var image = new Image { Source = picture, Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        var box = new InvokeBorder(() =>
        {
            StudioLook.HandOver(Keyboard.FocusedElement as FrameworkElement);
            host.Open(e.Path);
        })
        {
            Child = image,
            Background = Brushes.Transparent,
            Margin = new Thickness(0, 0, 0, 10),
            Role = () => Radii.Row,
            ToolTip = e.Caption.Length > 0 ? e.Caption : Tr("근거 이미지", "Evidence"),
        };
        void Clip() => image.Clip = SmoothBorder.Shape(new Rect(image.RenderSize), box.CornerRadius);
        image.SizeChanged += (_, _) => Clip();
        box.Look = _ => Clip();
        box.TakePointer();
        box.TakeKeyboard();
        return box;
    }
}
