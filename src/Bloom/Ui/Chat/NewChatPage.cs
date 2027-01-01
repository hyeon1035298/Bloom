using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Ai;

namespace Bloom.Ui;

/// What stands under the composer of a chat nothing has been asked in yet: a card for each AI, and under them the
/// conversations to go on with. In a low window the conversations go first, then the AIs' cards scroll, so the composer
/// over them is never pushed out.
internal sealed class NewChatPage : Panel
{
    /// Between two cards, and between the AIs and the conversations.
    private const double CardGap = 12, Between = 32;

    /// The narrowest an AI's card and a conversation's can be.
    private const double AiLeast = 200, ResumeLeast = 240;

    private readonly CardRows ais = new(AiLeast, CardGap) { Fewest = 2 };
    private readonly CardRows resumes = new(ResumeLeast, CardGap) { Fewest = ResumeChats.Most, Most = ResumeChats.Most, OneRow = true };
    private readonly ScrollViewer sides;
    private readonly StackPanel resume = new();
    private readonly TextBlock resumeHead = Theme.T(Tr("이어서 할 대화", "Pick up where you left off"), SideSpace.PartWords, Theme.P.Text, Theme.Medium, false);
    private bool resumed;

    private double reach;

    /// How tall the AIs' cards stand, without `reach`.
    private double cards;

    public NewChatPage()
    {
        ClipToBounds = true;
        sides = new ScrollViewer { Content = ais, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Template = Launcher.ThinScroll() };
        resume.Children.Add(resumeHead);
        resume.Children.Add(resumes);
        Children.Add(sides);
        Children.Add(resume);
    }

    /// `chats`: a card each. The card that had the focus is made anew with the others: the one of its name has it then,
    /// else the one in its place.
    public void Show(IEnumerable<AiCard> choices, IEnumerable<ResumeCard> chats)
    {
        var scope = FocusManager.GetFocusScope(this);
        var held = FocusManager.GetFocusedElement(scope) as FrameworkElement;
        bool ai = held is AiCard, typed = held?.IsKeyboardFocused == true;
        int place = held is null ? -1 : (ai ? ais.Children : resumes.Children).IndexOf(held);
        Fill(choices, chats);
        if (place < 0) return;
        var made = (ai ? ais.Children : resumes.Children).OfType<FrameworkElement>().ToList();
        string name = AutomationProperties.GetName(held!);
        var next = made.Where(c => AutomationProperties.GetName(c) == name).MinBy(c => Math.Abs(made.IndexOf(c) - place)) ?? made.ElementAtOrDefault(Math.Min(place, made.Count - 1));
        if (typed) next?.Focus();
        else if (next is not null) FocusManager.SetFocusedElement(scope, next); // the window is not the active one: the card has the keyboard when it is again
    }

    /// What was said last in the conversations shown, in their order: the cards stay the ones they are.
    public void Say(IReadOnlyList<string?> words)
    {
        for (int i = 0; i < words.Count && i < resumes.Children.Count; i++)
            if (resumes.Children[i] is ResumeCard card) card.Say(words[i]);
    }

    private void Fill(IEnumerable<AiCard> choices, IEnumerable<ResumeCard> chats)
    {
        ais.Children.Clear();
        foreach (var card in choices) ais.Children.Add(card);
        resumes.Children.Clear();
        foreach (var chat in chats) resumes.Children.Add(chat);
        reach = 0;
        ais.Margin = new Thickness(reach, 0, reach, reach);
        resume.Margin = new Thickness(0, Between, 0, 0);
        resumeHead.FontSize = SideSpace.PartWords;
        resumeHead.Foreground = Theme.P.TextFaint;
        resumeHead.Margin = new Thickness(0, 0, 0, CardGap);
        InvalidateMeasure();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double wide = availableSize.Width + 2 * reach;
        sides.Measure(new Size(wide, double.PositiveInfinity));
        resume.Measure(new Size(availableSize.Width, double.PositiveInfinity));
        cards = sides.DesiredSize.Height - reach;
        resumed = resumes.Children.Count > 0 && cards + resume.DesiredSize.Height <= availableSize.Height;
        // out of the Tab order and at rest where they do not fit (a ring of work turns only in sight); still measured
        resume.Visibility = resumed ? Visibility.Visible : Visibility.Hidden;
        if (cards > availableSize.Height)
        {
            cards = availableSize.Height;
            sides.Measure(new Size(wide, cards + reach));
        }
        return new Size(sides.DesiredSize.Width - 2 * reach, Math.Min(availableSize.Height, cards + (resumed ? resume.DesiredSize.Height : 0)));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double tall = Math.Min(cards, finalSize.Height);
        sides.Arrange(new Rect(-reach, 0, finalSize.Width + 2 * reach, tall + reach));
        // out of sight, not merely under the edge, where it would not fit whole
        resume.Arrange(new Rect(0, resumed ? tall : finalSize.Height, finalSize.Width, resume.DesiredSize.Height));
        return finalSize;
    }

    protected override Geometry GetLayoutClip(Size layoutSlotSize) => new RectangleGeometry(new Rect(-reach, 0, RenderSize.Width + 2 * reach, RenderSize.Height));

    /// QA: the AIs offered and the conversations shown, as their cards say.
    internal (IReadOnlyList<string> Ais, IReadOnlyList<string> Chats) ForQa =>
        (ais.Children.OfType<AiCard>().Select(c => c.ToolTip.ToString()!).ToList(), resumed ? resumes.Children.OfType<FrameworkElement>().Select(c => c.ToolTip.ToString()!).ToList() : []);
}
