using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Bloom.Ai;
using Bloom.App;
using Bloom.Core;

namespace Bloom.Ui;

/// The page of a chat nothing has been asked in yet: a greeting, the composer under it, and under that a card for each AI
/// with what is left of its plan and the conversations to go on with (NewChatPage). The composer is the conversation's
/// own: it stays in its row of the page, which moves to the foot with the first message, so what is typed, the cursor and
/// the words an input method is still putting together stay as they are.
internal sealed partial class ChatWindow
{
    /// The conversation's row and the new page's: one of the two takes the room the composer leaves.
    private readonly RowDefinition talkRow = new() { Height = new GridLength(1, GridUnitType.Star) };
    private readonly RowDefinition newRow = new() { Height = new GridLength(0) };

    private readonly NewChatPage newPage = new() { Visibility = Visibility.Collapsed };
    private bool fresh; // the new page is what shows
    private string newShown = ""; // what the cards say now, to tell when they are to be made again

    /// The greeting: its size and line, its room over it and under it, and the cards' under the composer.
    private const double GreetingSize = 32;
    private const double GreetingLine = 42;
    private const double NewCardsAbove = 16;
    private const double NewTopUsual = 40, NewBelowGreeting = 20;
    private const double NewNeedAbove = 14; // between the greeting and a missing tool's row

    /// How tall the page's own parts are together, and the share of what is left over them that goes over the greeting: in
    /// a tall window the page stands a little under the head rather than right at it. A window too low for the parts takes
    /// the same share off that room.
    private const double NewShareAbove = 0.35, NewTopTallest = 240;
    private const double NewTall = 640;
    private const double NewTopLeast = 16;

    /// The composer's room for words on the new page: as in a window of the first size, less in a low one.
    private const double NewWordsLeast = 32;
    private const double NewWordsMost = 134;
    private const double NewWordsBeside = 600;

    /// The page as the chat is: the new one's, or a conversation over the composer.
    private void PaintPage()
    {
        bool now = NewOpen;
        if (now != fresh)
        {
            fresh = now;
            talkRow.Height = now ? GridLength.Auto : new GridLength(1, GridUnitType.Star);
            newRow.Height = now ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            newPage.Visibility = now ? Visibility.Visible : Visibility.Collapsed;
            ShapeComposer();
            LayPage();
        }
        PaintNewPage();
    }

    /// The new page's parts in a page `tall` under the head, `inset` clear at both sides; `edge`: from the page to the
    /// window's own.
    private void LayNewPage(double tall, double inset, Thickness edge)
    {
        double spare = (tall - NewTall) * NewShareAbove;
        double top = spare < 0 ? Math.Max(NewTopLeast, NewTopUsual + spare) : Math.Clamp(spare, NewTopUsual, NewTopTallest);
        chat.Around = new Thickness(inset, top, inset, NewBelowGreeting);
        composerCard.Margin = new Thickness(inset, 0, inset + edge.Right, 0);
        input.MinHeight = Math.Clamp(tall - NewWordsBeside, NewWordsLeast, NewWordsMost);
        newPage.Margin = new Thickness(inset, NewCardsAbove, inset + edge.Right, edge.Bottom); // its cards' corners stay clear of the window's
        newPage.MaxWidth = layout.Read;
    }

    /// The new page's cards, made again only when what they say changed.
    private void PaintNewPage()
    {
        if (!fresh) return;
        var choices = IsT3Chat ? ChatChoices.OfT3(T3.Catalog, thread, Settings.Current.T3Pick, T3.Rows, t3Usage) : ChatChoices.Own(thread);
        var chats = ResumeChats.Pick(Resumable()).ConvertAll(c => c with { Words = LastWordsOf(c) });
        string shown = string.Join("\n", choices.Select(c => $"{c.Key}|{c.Name}|{c.Model}|{c.Chosen}|{c.Usage?.Words}|{c.Usage?.Low}|{c.Usage?.Plan}|{(c.Usage?.Resets is { } at ? TimerWords.Away(at - DateTime.Now) : "")}")) + "\n\n" +
            string.Join("\n", chats.Select(c => $"{c.Key}|{c.Title}|{c.Model}|{c.Waits}|{c.Works}|{Engine.Ago(c.Updated)}|{c.Folder}")) + $"\n{UiStyle.Key}|{Theme.P.Dark}";
        if (IsT3Chat) _ = ReadChoices();
        if (shown == newShown) newPage.Say(chats.ConvertAll(c => c.Words));
        else
        {
            newShown = shown;
            newPage.Show(choices.Select(c => new AiCard(c, ModelName(c.Model), () => StartOn(c))), chats.Select(c => new ResumeCard(c, () => Open(c.Chat ?? T3.Chat(c.Row!)))));
        }
        if (!Seen) return;
        foreach (var chat in chats)
            if (chat.Row is { } row) _ = ReadLastWords(row);
    }

    private string ModelName(string model) => AiModels.IsT3(model) ? T3.ModelLabel(model) : AiModels.Name(model);

    /// T3's list of AIs, where it has not been read yet.
    private async Task ReadChoices()
    {
        if (T3.Catalog is not null || !T3Allowed || !T3.Present || readingChoices) return;
        readingChoices = true;
        try
        {
            if (await T3.AccountCatalog() is not null && fresh && !Dispatcher.HasShutdownStarted) Header();
        }
        catch (OperationCanceledException) { } // closing the chat
        finally
        {
            readingChoices = false;
        }
    }

    private bool readingChoices;

    /// A card pressed: the new chat goes on that AI, on the model last used there. What is typed stays.
    private void StartOn(ChatChoice choice)
    {
        if (!choice.Chosen && fresh && !checkingSend)
        {
            if (thread.T3 is not null) T3.SetModel(thread, choice.Model);
            else Chats.SetModel(thread, choice.Model);
            host.Chats.Chosen(thread);
            Header();
        }
        input.Focus();
    }

    /// What was said last in a conversation offered; null for a T3 thread whose words have not been read yet.
    private string? LastWordsOf(ResumeChat c) => c.Chat is { } own ? ResumeChats.LastWords(own) : T3.LastWords(c.Row!);

    /// A T3 thread's last words, where the list has it otherwise than when they were read: its card takes them in when
    /// they come.
    private async Task ReadLastWords(T3Row row)
    {
        if (await T3.ReadLastWords(row) && fresh && !Dispatcher.HasShutdownStarted) PaintNewPage();
    }

    /// The conversations that can be gone on with: Bloom's with a message in them, and T3's not marked done there. Their
    /// last words are read only for those picked (LastWordsOf), as there can be hundreds with long answers.
    private IEnumerable<ResumeChat> Resumable()
    {
        foreach (var t in host.Chats.Threads)
        {
            if (t.MessageCount == 0 || ReferenceEquals(t, thread)) continue;
            yield return new ResumeChat(t.Id, NameOf(t), t.Model, null, Engine.Waits(t), t.Busy,
                DateTimeOffset.FromUnixTimeMilliseconds(t.Updated).LocalDateTime, null)
            { Chat = t };
        }
        if (!T3.Present) yield break;
        foreach (var r in T3.Rows)
        {
            if (r.Settled || r.Archived) continue;
            string model = r.Instance.Length > 0 && r.Model.Length > 0 ? AiModels.T3(r.Instance, r.Model) : AiModels.T3Unset;
            yield return new ResumeChat("t3:" + r.Id, T3Name(r), model, null, r.Waits, r.Active,
                r.Updated.ToLocalTime(), T3.Projects.FirstOrDefault(p => p.Id == r.ProjectId)?.Title)
            { Row = r };
        }
    }

    /// What an empty conversation shows: the greeting on the new page; for a T3 thread still being read, that it is.
    private FrameworkElement? Greeting(ChatThread t)
    {
        if (t.T3 is { ThreadId: not null })
        {
            var reading = Theme.T(T3Online == false ? "" : Tr("대화를 불러오는 중…", "Loading chat…"), WideAnswer.WhoText, Theme.P.TextFaint, Theme.Regular, false);
            reading.HorizontalAlignment = HorizontalAlignment.Left;
            return reading;
        }
        var greeting = new TextBlock
        {
            Text = Tr("무엇이든 물어보세요", "Ask anything"),
            FontFamily = Theme.Sans,
            FontSize = GreetingSize,
            FontWeight = StyleForm.Now.Words.Figure,
            LineHeight = GreetingLine,
            Foreground = Theme.P.Text,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        if (chat.Need(t) is not { } need) return greeting;
        need.HorizontalAlignment = HorizontalAlignment.Left;
        need.Margin = new Thickness(0, NewNeedAbove, 0, 0);
        return new StackPanel { Children = { greeting, need } };
    }

    /// QA: what the new page offers.
    internal (IReadOnlyList<string> Ais, IReadOnlyList<string> Chats) NewPageForQa => newPage.ForQa;
}
