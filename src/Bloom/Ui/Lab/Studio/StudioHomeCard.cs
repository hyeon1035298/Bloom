using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.App;
using Bloom.Lab;

namespace Bloom.Ui;

/// An earlier job on 모두 보기: its picture large, its name, its tool and when it was made; ⋯ on the picture under the
/// pointer. The picture is read only once the card comes near the view (Load).
internal sealed class StudioHomeCard : StudioButton
{
    private const double KeySide = 28, Lines = 48, PictureHeight = 146;

    /// The room under a card, before the next row of them.
    private const double Below = 12;

    /// A card's height: its picture and the two lines under it.
    public static double Tall => PictureHeight + Lines;

    private readonly StudioThumb picture = new(PictureHeight, () => Radii.Raised);
    private readonly StudioMark mark = new();
    private readonly StudioName name;
    private readonly IStudioOwner owner;
    private bool loaded;

    /// `beside`: the room at its two sides.
    public StudioHomeCard(LabSession s, IStudioOwner owner, double beside)
    {
        Session = s;
        this.owner = owner;
        Margin = new Thickness(beside, 0, beside, Below);
        Role = () => Radii.Raised;
        Background = Brushes.Transparent;
        var content = new StackPanel();
        Child = content;
        Cursor = Cursors.Hand;
        var top = new Grid();
        top.Children.Add(picture);
        var veil = new SmoothBorder { Role = () => Radii.Raised, BorderBrush = Theme.P.TextFaint, BorderThickness = new Thickness(1.5), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
        top.Children.Add(veil);
        top.Children.Add(mark);
        var more = StudioLook.Key(StudioLook.MoreGlyph, Tr("더보기", "More"), b => owner.Menu.Open(owner.JobActions(Session, b), b), KeySide);
        var plate = new SmoothBorder { Background = Theme.P.Solid, Role = () => Radii.Control(KeySide), Child = more, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 7, 7), Visibility = Visibility.Collapsed };
        top.Children.Add(plate);
        content.Children.Add(top);

        var words = ToolWords.Name(LabHomeBlocks.Title(s));
        words.ToolTip = words.Text;
        name = new StudioName(words) { Margin = new Thickness(3, 8, 3, 0) };
        content.Children.Add(name);
        var line = new DockPanel { Margin = new Thickness(3, 1, 3, 0) };
        var when = StudioRow.Meta(Engine.Ago(s.Created));
        DockPanel.SetDock(when, Dock.Right);
        line.Children.Add(when);
        line.Children.Add(StudioRow.Meta(LabKindText.Name(s.Kind)));
        content.Children.Add(line);
        mark.Show(owner.Runs(s), s.Unseen == true);

        void Looked() => veil.Visibility = plate.Visibility = IsMouseOver || IsKeyboardFocusWithin ? Visibility.Visible : Visibility.Collapsed;
        MouseEnter += (_, _) => Looked();
        MouseLeave += (_, _) => Looked();
        IsKeyboardFocusWithinChanged += (_, _) => Looked();
        Bind(() =>
        {
            if (!name.Editing) owner.OpenJob(Session);
        }, words.Text);
        MouseRightButtonUp += (_, e) =>
        {
            owner.Menu.Open(owner.JobActions(Session, null));
            e.Handled = true;
        };
    }

    public LabSession Session { get; private set; }
    public bool Editing => name.Editing;

    /// The same job read again: its name, its mark, and its picture the next time the card is near the view.
    public void Take(LabSession s)
    {
        Session = s;
        name.Words.Text = LabHomeBlocks.Title(s);
        name.Words.ToolTip = name.Words.Text;
        AutomationProperties.SetName(this, name.Words.Text);
        mark.Show(owner.Runs(s), s.Unseen == true);
        loaded = false;
    }

    /// The picture read `width` device pixels wide, once.
    public void Load(StudioThumbs thumbs, int width)
    {
        if (loaded) return;
        loaded = true;
        picture.Show(Session, thumbs, width);
    }

    public void Rename() => name.Edit(Session.Title, text => owner.Rename(Session, text));
}
