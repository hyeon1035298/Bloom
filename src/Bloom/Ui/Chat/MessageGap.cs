using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using Bloom.Ai;
using Bloom.Core;

namespace Bloom.Ui;

/// Messages of a conversation that are not drawn yet (ChatView.Gaps.cs): the empty room they will take in the list.
/// `from`, `to`: their places in the conversation, `to` the first one after them. `messages`: the conversation's.
/// `reach`: draws one of them and brings it into view.
internal sealed class MessageGap(int from, int to, double tall, IReadOnlyList<ChatMessage> messages, Action<ChatMessage> reach) : FrameworkElement
{
    private readonly IReadOnlyList<ChatMessage> messages = messages;
    private readonly Action<ChatMessage> reach = reach;
    private int from = from, to = to;
    private double tall = tall;

    public int From
    {
        get => from;
        set
        {
            from = value;
            Fewer();
        }
    }

    public int To
    {
        get => to;
        set
        {
            to = value;
            Fewer();
        }
    }

    public bool Empty => From >= To;

    public double Tall
    {
        get => tall;
        set
        {
            if (tall == value) return;
            tall = value;
            InvalidateMeasure();
        }
    }

    /// The room a message leaves that was `took` tall and is drawn now, so that what stands around the gap stays where it
    /// is. `guess`: what the messages still in it should take; the room is that again once it is far from it.
    public void Give(double took, double guess)
    {
        double left = Tall - took;
        Tall = left >= guess / 2 && left <= guess * 2 ? left : guess;
    }

    protected override Size MeasureOverride(Size availableSize) => new(0, Tall);

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    /// The messages that are left are all a screen reader finds here from now on.
    private void Fewer() => UIElementAutomationPeer.FromElement(this)?.ResetChildrenCache();

    /// For a screen reader the gap itself is nothing, but each message in it is there with its words, so that one walk
    /// through the conversation meets all of it. None is drawn for that: WPF makes these by itself once any program on the
    /// PC listens to UI Automation, and rows that change during a walk end it early.
    private sealed class Peer : FrameworkElementAutomationPeer
    {
        private readonly MessageGap gap;
        private readonly int first;
        private readonly List<AutomationPeer> all; // kept, as a gap only loses messages: each stays the same one for who reads

        public Peer(MessageGap gap) : base(gap)
        {
            this.gap = gap;
            first = gap.From;
            all = [.. gap.messages.Skip(gap.From).Take(gap.To - gap.From).Select(m => new MessagePeer(gap, m))];
        }

        protected override List<AutomationPeer> GetChildrenCore() => [.. all.Skip(gap.From - first).Take(gap.To - gap.From)];

        protected override bool IsControlElementCore() => false;

        protected override bool IsContentElementCore() => false;
    }

    /// One message of the gap: its words, and the way to it (it is drawn once it is scrolled to).
    private sealed class MessagePeer(MessageGap gap, ChatMessage message) : FrameworkElementAutomationPeer(gap), IScrollItemProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;

        protected override string GetNameCore()
        {
            string words = message.Role == "user" ? message.Text : MarkdownText.Plain(message.Text);
            return words.Length > 0 ? words : QuestionRail.Line(message);
        }

        public override object? GetPattern(PatternInterface patternInterface) => patternInterface == PatternInterface.ScrollItem ? this : base.GetPattern(patternInterface);

        public void ScrollIntoView() => gap.reach(message);
    }
}
