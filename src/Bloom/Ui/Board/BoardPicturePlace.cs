using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Search;

namespace Bloom.Ui.Board;

/// A place for one picture in a panel: the picture small with the place's letter on it, or a plus while there is none.
/// Pressed, it asks for a file; a picture dropped on it goes there, and one pasted while it has the pointer or the
/// keyboard.
internal sealed class BoardPicturePlace : InvokeBorder
{
    private const double Wide = 88, Tall = 64, Edge = 1.5;

    /// Sharp on a screen at 200 %.
    private const int DecodeWidth = (int)Wide * 2;

    private readonly Action<BoardPaste.Content> take;
    private readonly Func<int, Action, ImageSource?> find;
    private readonly SmoothBorder picture = new() { Role = () => Radii.Row };
    private readonly TextBlock plus = Theme.Glyph(G.Add, 13, Theme.P.TextDim);

    /// `find` gives the picture decoded for a width in pixels, null when there is none or not yet: then it calls back.
    public BoardPicturePlace(char letter, Action pick, Action<BoardPaste.Content> take, Func<int, Action, ImageSource?> find) : base(pick)
    {
        this.take = take;
        this.find = find;
        Width = Wide;
        Height = Tall;
        Role = () => Radii.Row;
        AllowDrop = true;
        string name = Tr($"{letter} 이미지 고르기", $"Choose image {letter}");
        ToolTip = Tr("이미지 파일을 고릅니다. 여기에 끌어다 놓거나 붙여넣어도 됩니다.", "Choose an image file. You can also drop or paste one here.");
        AutomationProperties.SetName(this, name);

        var mark = BoardPanelKit.Pill(letter.ToString(), Theme.P.Text, Theme.P.Solid);
        mark.Margin = new Thickness(5);
        mark.VerticalAlignment = VerticalAlignment.Bottom;
        plus.HorizontalAlignment = HorizontalAlignment.Center;
        Child = new Grid { Children = { plus, picture, mark } };
        ButtonLook.Apply(this);
        BorderThickness = new Thickness(Edge);
        TakePointer();
        TakeKeyboard();
        Refresh();
    }

    /// The place under the pointer, if any.
    public static BoardPicturePlace? Under()
    {
        for (var at = Mouse.DirectlyOver as DependencyObject; at is Visual; at = VisualTreeHelper.GetParent(at))
            if (at is BoardPicturePlace place) return place;
        return null;
    }

    /// The picture the place has now.
    public void Refresh()
    {
        var found = find(DecodeWidth, Refresh);
        picture.Background = found is null ? null : new ImageBrush(found) { Stretch = Stretch.UniformToFill };
        plus.Visibility = found is null ? Visibility.Visible : Visibility.Collapsed;
    }

    public void Paste()
    {
        if (BoardPaste.Read() is { } content && (content.Picture is not null || content.Files is not null)) take(content);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Key != Key.V || Keyboard.Modifiers != ModifierKeys.Control) return;
        e.Handled = true;
        Paste();
    }

    protected override void OnDragOver(DragEventArgs e)
    {
        base.OnDragOver(e);
        bool files = e.Data.GetDataPresent(DataFormats.FileDrop);
        e.Effects = files ? DragDropEffects.Copy : DragDropEffects.None;
        BorderBrush = files ? Theme.P.TextDim : null;
        e.Handled = true;
    }

    protected override void OnDragLeave(DragEventArgs e)
    {
        base.OnDragLeave(e);
        BorderBrush = null;
    }

    protected override void OnDrop(DragEventArgs e)
    {
        base.OnDrop(e);
        BorderBrush = null;
        e.Handled = true;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files) take(new BoardPaste.Content(null, [.. files.Where(f => f.Length > 0)], null));
    }
}
