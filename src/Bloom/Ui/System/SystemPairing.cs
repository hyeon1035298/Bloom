using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Bloom.App;

namespace Bloom.Ui;

/// What a device shows under its name while it is being paired, or was not: the number both have, or the field for its PIN,
/// then what is to be done and the buttons for that.
internal sealed class SystemPairing : StackPanel
{
    private const double NumberSize = 27, NumberHigh = 36, NumberUnder = 6, FieldUnder = 10, WordsUnder = 9, ButtonGap = 8, WordsSize = 13;

    public SystemPairing(PcPairing pairing, SystemPages pages)
    {
        SystemField? pin = null;
        if (pairing.Step is PcPairStep.SameNumber or PcPairStep.TypeOnDevice)
        {
            var number = Figure.Of(pairing.Number, NumberSize, Theme.P.Text);
            (number.HorizontalAlignment, number.VerticalAlignment) = (HorizontalAlignment.Left, VerticalAlignment.Center);
            Children.Add(new Border { Height = NumberHigh, Margin = new Thickness(0, 0, 0, NumberUnder), Child = number });
        }
        if (pairing.Step == PcPairStep.EnterPin)
        {
            pin = new SystemField("PIN", secret: false) { Margin = new Thickness(0, 0, 0, FieldUnder) };
            pin.Entered += () => pages.Enter(pin.Typed);
            Children.Add(pin);
        }
        var words = Theme.T("", WordsSize, pairing.Step == PcPairStep.Failed ? Theme.P.Warn : Theme.P.TextDim, ellipsis: false);
        words.TextWrapping = TextWrapping.Wrap;
        words.Margin = new Thickness(0, 0, 0, WordsUnder);
        SystemPieces.Say(words, pairing.Words);
        Children.Add(words);

        var buttons = new DockPanel { LastChildFill = false };
        void Button(string label, string place, System.Action click, bool primary = false)
        {
            var button = SystemPieces.Button(label, click, primary, plane: true);
            button.Margin = new Thickness(buttons.Children.Count == 0 ? 0 : ButtonGap, 0, 0, 0);
            AutomationProperties.SetAutomationId(button, place);
            DockPanel.SetDock(button, Dock.Right);
            buttons.Children.Insert(0, button);
        }
        Button(Tr("취소", "Cancel"), SystemPages.Cancel, () => pages.Escape());
        if (pairing.Step == PcPairStep.SameNumber) Button(Tr("같음", "They match"), SystemPages.Again, () => pages.Enter(""), primary: true);
        if (pin is not null) Button(Tr("연결", "Connect"), SystemPages.Again, () => pages.Enter(pin.Typed), primary: true);
        if (pairing.Step == PcPairStep.Failed) Button(Tr("다시 시도", "Retry"), SystemPages.Again, () => pages.Pair(pairing.Device), primary: true);
        Children.Add(buttons);
    }
}
