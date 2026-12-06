using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// One layer of the layered prompt as a card: its slot tag, its name, the prompt on one line (a click opens it to its
/// whole length) and 복사. A slot with nothing in it is dim and has nothing to copy; L5 says what fills it.
internal sealed class PromptLayerCard : SmoothBorder
{
    private const double EmptyOpacity = 0.6;

    private readonly TextBlock name = Theme.T("", 11.5, Theme.P.TextDim, Theme.Regular);
    private readonly TextBlock prompt = Theme.T("", 12.5, Theme.P.Text, Theme.Regular);
    private readonly PromptGhostButton copyButton;
    private PromptLayer layer;
    private bool open;

    public PromptLayerCard(PromptLayer layer, Action<string> copy)
    {
        this.layer = layer;
        var tag = new SmoothBorder
        {
            Width = 28,
            Height = 20,
            CornerRadius = new CornerRadius(6),
            Background = Theme.P.Hover,
            VerticalAlignment = VerticalAlignment.Center,
            Child = Theme.Label(layer.Id, 11, Theme.P.TextDim, Theme.Semi, inBorder: true),
        };
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(11, 0, 8, 0) };
        text.Children.Add(name);
        text.Children.Add(prompt);
        copyButton = new PromptGhostButton(G.Copy, Tr("복사", "Copy"), () =>
        {
            copy(this.layer.Prompt);
            copyButton!.Flash(Tr("복사됨", "Copied"));
        });
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(text, 1);
        Grid.SetColumn(copyButton, 2);
        row.Children.Add(tag);
        row.Children.Add(text);
        row.Children.Add(copyButton);
        Role = () => Radii.Card(12);
        Background = Theme.P.Card;
        Padding = new Thickness(10, 7, 6, 8);
        Cursor = Cursors.Hand;
        Child = row;
        MouseLeftButtonUp += (_, e) =>
        {
            if (layer.Prompt.Length == 0) return;
            open = !open;
            Fill();
            e.Handled = true;
        };
        Fill();
    }

    /// The slot this card shows.
    public string Id => layer.Id;

    /// Shows another text for the slot (a revision); the card stays as open or closed as it was.
    public void Set(PromptLayer next)
    {
        layer = next;
        Fill();
    }

    private void Fill()
    {
        bool empty = layer.Prompt.Length == 0;
        name.Text = layer.Name.Length > 0 ? layer.Name : layer.Id;
        prompt.Text = !empty ? layer.Prompt : layer.Id == "L5" ? Tr("캐릭터 그림을 넣으면 채워짐", "Filled when a character picture is added") : Tr("비어 있음", "Empty");
        prompt.Foreground = empty ? Theme.P.TextFaint : Theme.P.Text;
        prompt.TextTrimming = open && !empty ? TextTrimming.None : TextTrimming.CharacterEllipsis;
        prompt.TextWrapping = open && !empty ? TextWrapping.Wrap : TextWrapping.NoWrap;
        Opacity = empty ? EmptyOpacity : 1;
        copyButton.Visibility = empty ? Visibility.Hidden : Visibility.Visible;
        ToolTip = empty ? null : open ? Tr("눌러서 접기", "Click to fold") : Tr("눌러서 펼치기", "Click to open");
    }
}
