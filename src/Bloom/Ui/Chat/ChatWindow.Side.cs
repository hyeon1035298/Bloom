using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The chat window's side: three lines at its head (새 대화, 대화 찾기, 디자인 실험실 while it is on), the list under them
/// (ChatWindow.Sessions), and the account at its foot (ChatWindow.Account). The lab's page takes the whole window, the
/// side's place too. One line of the whole side is chosen at a time: 새 대화 while nothing has been asked in the open chat
/// yet, else the open conversation's row.
internal sealed partial class ChatWindow
{
    private readonly Grid sidePanel = new();
    private readonly ChoiceList list = new();
    private readonly ScrollViewer listScroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Background = Brushes.Transparent };
    private readonly ContentControl running = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch };

    private readonly StackPanel sideLines = new() { Margin = new Thickness(0, SideSpace.First, 0, SideSpace.Top) };
    private SideRow newLine = null!, labLine = null!;
    private SideFind finder = null!;

    /// At the end of the field: picking several conversations, to delete them (ChatWindow.Select).
    private SmoothBorder severalKey = null!;

    /// The field of 대화 찾기.
    private TextBox find = null!;

    /// Segoe Fluent's "Edit" pen, and the size of the arrow at the end of a line that leads into another place.
    private const char NewGlyph = '\uE70F';
    private const double LineArrow = 10;

    /// The list melts where it runs under the line over it or the account below.
    private EdgeFade? listFade;

    private FrameworkElement BuildSide()
    {
        var side = sidePanel;
        foreach (var height in new[] { GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto })
            side.RowDefinitions.Add(new RowDefinition { Height = height });

        newLine = Line(NewGlyph, Tr("새 대화", "New chat"), Tr("새 대화 (Ctrl+N)", "New chat (Ctrl+N)"), () => Open(host.Chats.New()));
        labLine = Line(G.Palette, Tr("디자인 실험실", "Design Lab"), null, ShowLab, into: true);
        severalKey = SmallButton(G.Several, Tr("여러 개 고르기", "Select multiple"), _ =>
        {
            if (selecting) EndSelect();
            else StartSelect();
        }, on: () => selecting);
        finder = new SideFind(severalKey) { Holds = () => selecting };
        find = finder.Box;
        find.TextChanged += (_, _) =>
        {
            if (T3.Present) FindOnT3();
            BuildList();
        };
        find.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            OpenFound();
            e.Handled = true;
        };
        foreach (var line in new UIElement[] { newLine, finder, labLine }) sideLines.Children.Add(line);
        WindowChrome.SetIsHitTestVisibleInChrome(sideLines, true); // the window's caption lies over them
        side.Children.Add(sideLines);
        // over the list only while it runs on past it
        var sideRule = new PartLine { Visibility = Visibility.Hidden };
        listScroll.ScrollChanged += (_, e) =>
        {
            if (ReferenceEquals(e.OriginalSource, listScroll)) sideRule.Visibility = listScroll.VerticalOffset > 0.5 ? Visibility.Visible : Visibility.Hidden;
        };
        Grid.SetRow(sideRule, 1);
        side.Children.Add(sideRule);

        listScroll.Content = list;
        listScroll.Template = Launcher.ThinScroll();
        listFade = new EdgeFade(listScroll);
        list.Margin = new Thickness(0, 0, 0, SideSpace.Top);
        Grid.SetRow(listScroll, 2);
        side.Children.Add(listScroll);
        Grid.SetRow(running, 3);
        side.Children.Add(running);
        var account = AccountArea();
        Grid.SetRow(account, 4);
        side.Children.Add(account);
        PaintSideLines();
        return side;
    }

    /// One of the side's own lines. `into`: it leads into another place, which the arrow at its end says.
    private static SideRow Line(char glyph, string words, string? tip, System.Action run, bool into = false)
    {
        var row = new SideRow(Theme.Glyph(glyph, SideSpace.Mark, Theme.P.TextDim), SideRow.Title(words), into ? Theme.Glyph(G.Right, LineArrow, Theme.P.TextOnFrame) : null) { ToolTip = tip };
        row.TakeKeyboard(run);
        row.MouseLeftButtonUp += (_, e) =>
        {
            run();
            e.Handled = true;
        };
        return row;
    }

    /// Nothing has been asked in the open chat yet.
    private bool NewOpen => !labSide && thread.Messages.Count == 0 && thread.T3 is not { ThreadId: not null };

    /// The lines as the settings and T3 have them, and whether 새 대화 is chosen.
    private void PaintSideLines()
    {
        labLine.Visibility = Settings.Current.LabOn ? Visibility.Visible : Visibility.Collapsed;
        finder.Say(Tr("대화 찾기", "Search chats"), T3.Present ? Tr("대화와 스레드 찾기", "Search chats and threads") : Tr("대화 찾기", "Search chats"), Tr("대화 찾기 (Ctrl+F)", "Search chats (Ctrl+F)"));
        newLine.Chosen = NewOpen;
    }

    /// The field opens with the cursor in it (Ctrl+F, Ctrl+L), or closes with nothing filtered.
    private void ShowFind(bool show)
    {
        if (show) finder.Open();
        else finder.Close();
    }

    /// Enter in the field: the first row that matches.
    private void OpenFound()
    {
        if (Matches().FirstOrDefault() is { } first) Open(first);
        else if (T3.Present && T3Matches().FirstOrDefault() is { } row) Open(T3.Chat(row));
    }

    /// What the style shapes here.
    private void ApplySideStyle() => listFade?.Refresh();
}
