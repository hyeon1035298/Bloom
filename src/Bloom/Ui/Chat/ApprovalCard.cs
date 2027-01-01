using System;
using System.Windows;
using System.Windows.Controls;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// What a T3 thread waits for a yes to, given in T3 (T3 lists no such request to its agents): the command, or what else
/// T3 says it is, and the way there. Of a thread Bloom only shows, whatever it waits for is answered there.
internal static class ApprovalCard
{
    private const double About = 14, AboutLine = 20, Gap = 12;

    public static FrameworkElement Make(AnswerWork? work, WaitTone by, bool viewOnly, Action open)
    {
        var all = new StackPanel();
        string title = viewOnly ? Tr("T3에서 답을 기다립니다", "Waiting for answer in T3")
            : work is { AsksCommand: true } ? Tr("명령 승인", "Command approval") : Tr("승인", "Approval");
        all.Children.Add(by.Head(title, viewOnly ? WaitTone.Reply : WaitTone.Approval));
        var line = new DockPanel { Margin = new Thickness(0, 16, 0, 0) };
        var step = ActionButton.Step(Tr("T3에서 열기", "Open in T3"), open);
        ((InvokeBorder)step).TakeKeyboard();
        var label = step.Child;
        step.Child = null;
        var mark = Theme.Glyph(G.NewWindow, 14, Theme.P.MainInk);
        mark.Margin = new Thickness(0, 0, ActionButton.Gap, 0);
        step.Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { mark, label } };
        step.VerticalAlignment = VerticalAlignment.Bottom;
        step.Margin = new Thickness(Gap, 0, 0, 0);
        DockPanel.SetDock(step, Dock.Right);
        line.Children.Add(step);
        if (work?.Asked is { } what && !viewOnly) line.Children.Add(DetailWell.Make(ToolText.Visible(what)));
        else
        {
            var words = Theme.T(Hangul.KeepAll(viewOnly ? T3Threads.ViewOnlyNote : Tr("권한 승인은 T3 앱에서만 할 수 있습니다.", "Permission requests can only be approved in the T3 app.")), About, Theme.P.TextDim, null, false);
            words.TextWrapping = TextWrapping.Wrap;
            words.LineHeight = AboutLine;
            line.Children.Add(words);
        }
        all.Children.Add(line);
        return WaitTone.Around(all);
    }
}
