using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Bloom.App;

namespace Bloom.Ui;

/// What an opened network shows under its name: where its password is typed, how joining it goes and the button that
/// begins it.
internal sealed class SystemJoin : StackPanel
{
    private const double LineOver = 10, LineHigh = 30, WordsUnder = 5;

    private readonly SystemField? field;
    private readonly TextBlock words = Theme.T("", PcText.Window.Words, Theme.P.TextDim, ellipsis: false);
    private readonly InvokeBorder join;

    /// `asks`: it takes a password.
    public SystemJoin(SystemPages pages, bool asks)
    {
        Asks = asks;
        words.TextWrapping = TextWrapping.Wrap;
        words.Margin = new Thickness(0, 0, 0, WordsUnder);
        void Enter() => pages.Enter(field?.Typed ?? "");
        join = SystemPieces.Button(Tr("연결", "Connect"), Enter, primary: true);
        AutomationProperties.SetAutomationId(join, SystemPages.Again);
        DockPanel.SetDock(join, Dock.Right);
        var line = new DockPanel { Height = LineHigh, LastChildFill = false, Children = { join } };
        if (asks)
        {
            field = new SystemField(Tr("비밀번호", "Password"), secret: true);
            field.Entered += Enter;
            Children.Add(field);
            line.Children.Add(SystemPieces.Tick(Tr("자동으로 연결", "Connect automatically"), pages.Automatic, on => pages.Automatic = on));
        }
        Children.Add(new StackPanel { Margin = new Thickness(0, asks ? LineOver : 0, 0, 0), Children = { words, line } });
    }

    public bool Asks { get; }

    /// How it goes; null: it waits to begin.
    public void Show(PcJoin? joining)
    {
        bool busy = joining is { Step: PcJoinStep.Connecting };
        words.Visibility = joining is null ? Visibility.Collapsed : Visibility.Visible;
        words.Foreground = busy ? Theme.P.TextDim : Theme.P.Warn;
        SystemPieces.Say(words, joining?.Words ?? "");
        join.IsEnabled = !busy;
        field?.IsEnabled = !busy;
    }
}
