using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using Bloom.Ai;
using Bloom.Core;

namespace Bloom.Ui;

/// The action a chat asks to take, its command or path in full and the scope of each possible answer.
internal static class AskCard
{
    public static FrameworkElement Make(ToolAsk ask, WaitTone by, Action<bool, bool> answer)
    {
        string type = ToolPermissions.IsMcp(ask.Key) ? Tr("MCP 도구 승인", "MCP Tool Approval")
            : ToolPermissions.IsFileOrCommand(ask.Key) ? Tr("파일과 명령 승인", "File and command approval") : Tr("PC 작업 승인", "PC Action Approval");
        int colon = ask.Says.IndexOf(": ", StringComparison.Ordinal);
        string verb = colon > 0 ? ask.Says[..colon] : "";
        bool detail = ask.Detail.Length > 0;
        var head = by.Head(detail && verb.Length > 0 ? verb : ask.Says, WaitTone.Approval);
        head.ToolTip = type;
        var all = new StackPanel { Children = { head } };
        if (detail)
        {
            var well = DetailWell.Make(ask.Detail);
            well.Margin = new Thickness(0, 16, 0, 0);
            all.Children.Add(well);
        }
        var keys = new List<SmoothBorder> { ActionButton.Step(Tr("거절", "Deny"), () => answer(false, false), ButtonTone.Plain) };
        // A question that must always be asked has no answer to remember.
        if (!ask.MustAsk)
        {
            string label = verb.Length > 0 ? Tr($"이 대화에서 ‘{verb}’ 항상 허용", $"Always allow ‘{verb}’ in this chat") : Tr("이 대화에서 항상 허용", "Always allow in this chat");
            var always = ActionButton.Step(label, () => answer(true, true), ButtonTone.Plain);
            always.ToolTip = label;
            keys.Add(always);
        }
        var allow = ActionButton.Step(Tr("허용", "Allow"), () => answer(true, false));
        allow.MinWidth = 92;
        keys.Add(allow);
        foreach (var key in keys) ((InvokeBorder)key).TakeKeyboard();
        var line = ActionButton.Line([.. keys]);
        line.Margin = new Thickness(0, 12, 0, 0);
        all.Children.Add(line);
        return WaitTone.Around(all);
    }
}
