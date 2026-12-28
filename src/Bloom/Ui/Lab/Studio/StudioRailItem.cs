using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using Bloom.Lab;

namespace Bloom.Ui;

/// An earlier job on the rail: its picture and its name under it. The one shown lies on a plane; StudioMark says that
/// it runs or has ended unseen.
internal sealed class StudioRailItem : StudioChoice
{
    private const double PictureHeight = 49;
    private const int PictureWidth = 200;

    private readonly StudioThumb picture = new(PictureHeight, () => Radii.Key);
    private readonly StudioMark mark = new();
    private readonly StudioName name;
    private readonly IStudioOwner owner;

    public StudioRailItem(LabSession s, IStudioOwner owner)
    {
        Session = s;
        this.owner = owner;
        Padding = new Thickness(5, 5, 5, 4);
        Margin = new Thickness(6, 0, 6, 2);
        var words = ToolWords.Name("");
        words.TextAlignment = TextAlignment.Center;
        name = new StudioName(words, TextAlignment.Center) { Margin = new Thickness(0, 4, 0, 0), HorizontalContentAlignment = HorizontalAlignment.Stretch };
        var top = new Grid();
        top.Children.Add(picture);
        top.Children.Add(mark);
        var col = new StackPanel();
        col.Children.Add(top);
        col.Children.Add(name);
        Child = col;
        Bind(() =>
        {
            if (!name.Editing) owner.OpenJob(Session);
        });
        MouseRightButtonUp += (_, e) =>
        {
            owner.Menu.Open(owner.JobActions(Session, null));
            e.Handled = true;
        };
    }

    public LabSession Session { get; private set; }

    /// The job as it is now.
    public void Paint(LabSession s, bool shown, bool running, StudioThumbs thumbs)
    {
        Session = s;
        string title = LabHomeBlocks.Title(s);
        name.Words.Text = title;
        AutomationProperties.SetName(this, title);
        ToolTip = title + "\n" + LabKindText.Name(s.Kind);
        On = shown;
        name.Words.Foreground = On ? Theme.P.Text : Theme.P.TextDim;
        picture.Show(s, thumbs, PictureWidth);
        mark.Show(running, s.Unseen == true);
    }

    public void Rename() => name.Edit(Session.Title, text => owner.Rename(Session, text));
}
