using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using Bloom.Ai;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// A conversation to go on with on the new chat's page: its mark (an orange dot while it waits on the user, a ring while
/// it works, else its AI's), its name, what was said in it last, and at its foot where it stands and the project it
/// works in. A press opens it.
internal sealed class ResumeCard : PageCard
{
    public const double Tall = 124;

    private const double Mark = 18, MarkGap = 10, NameText = TextSize.Row, Said = 13, SaidLine = 20, SaidLines = 2, SaidAbove = 7, Foot = 12, FolderMark = 12, FolderGap = 7;

    /// The card is as tall without words as with two lines of them.
    private readonly TextBlock said;

    public ResumeCard(ResumeChat chat, Action open) : base(chat.Title, chosen: false, open)
    {
        Height = Tall;
        Padding = new Thickness(15, 13, 15, 12);
        ToolTip = chat.Title + "\n" + AiModels.Who(chat.Model);
        var cells = new Grid();
        cells.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Mark + MarkGap) });
        cells.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cells.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        cells.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        cells.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var mark = MarkOf(chat);
        mark.HorizontalAlignment = HorizontalAlignment.Center;
        mark.VerticalAlignment = VerticalAlignment.Center;
        cells.Children.Add(new Border { Width = Mark, HorizontalAlignment = HorizontalAlignment.Left, Child = mark });
        Put(Theme.T(chat.Title, NameText, Theme.P.Text, Theme.Medium), 0);
        said = Theme.T("", Said, Theme.P.TextDim);
        said.TextWrapping = TextWrapping.Wrap;
        said.LineHeight = SaidLine;
        said.MaxHeight = SaidLine * SaidLines;
        said.VerticalAlignment = VerticalAlignment.Top;
        said.Margin = new Thickness(0, SaidAbove, 0, 0);
        Say(chat.Words);
        Put(said, 1);
        Put(FootOf(chat), 2);
        Child = cells;

        void Put(UIElement what, int row)
        {
            Grid.SetRow(what, row);
            Grid.SetColumn(what, 1);
            cells.Children.Add(what);
        }
    }

    public void Say(string? words) => said.Text = Hangul.KeepAll(words ?? "");

    internal static FrameworkElement MarkOf(ResumeChat chat) => chat.Waits ? new Ellipse { Width = 10, Height = 10, Fill = Theme.P.DockDot }
        : chat.Works ? new WorkRing(16, 2, Theme.P.Text)
        : AiMark.Of(AiMark.KindOf(chat.Model), 16);

    /// Where it stands: that it waits on the user, that it works, or when it was last used.
    internal static TextBlock StateOf(ResumeChat chat, double size) => chat.Waits ? Theme.T(TaskTone.Reply, size, TaskTone.WaitingInk, Theme.Semi, false)
        : Theme.T(chat.Works ? TaskTone.Running : Engine.Ago(chat.Updated), size, chat.Works ? TaskTone.RunningInk : Theme.P.TextFaint, Theme.Regular, false);

    private static DockPanel FootOf(ResumeChat chat)
    {
        var foot = new DockPanel { LastChildFill = false };
        foot.Children.Add(StateOf(chat, Foot));
        if (chat.Folder is not { } folder) return foot;
        var place = new DockPanel { Margin = new Thickness(MarkGap, 0, 0, 0) };
        var mark = Theme.Glyph(G.Folder, FolderMark, Theme.P.TextFaint);
        mark.Margin = new Thickness(0, 0, FolderGap, 0);
        place.Children.Add(mark);
        place.Children.Add(Theme.T(folder, Foot, Theme.P.TextFaint));
        DockPanel.SetDock(place, Dock.Right);
        foot.Children.Add(place);
        return foot;
    }
}
