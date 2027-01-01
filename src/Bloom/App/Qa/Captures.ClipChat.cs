using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Bloom.Ai;
using Bloom.Ui;

namespace Bloom.App;

internal static partial class Captures
{
    /// clip-chat: the AI chat window. A question in a new chat, the answer with its table and the files it made, and a thread of
    /// T3's whose commands, changed files and running command are cards.
    private static Task ChatClip(Host host, Launcher w, string dir) => OnMadeUpHome(host, w, dir, "clip-chat", async (_, check) =>
    {
        const double wide = 1200, high = 740;
        var t3 = host.Chats.T3;
        var row = t3.Rows.First(r => r.Id == "qa-t1");
        var work = ChatRunning();
        var answer = ChatMade(Path.Combine(dir, "made")).Messages[^1];
        using var stage = new ClipStage(wide + 2 * ClipEdge, high + 2 * ClipEdge, BackPicture("dark"));
        Theme.Apply("dark");
        var t = host.Chats.New();
        var cw = new ChatWindow(host, t) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, ShowActivated = false, Width = wide, Height = high };
        cw.Show();
        var all = (FrameworkElement)cw.Content;
        ChatView view = Seen<ChatView>(all).First();
        cw.Open(t3.ChatForQa(row, work)); // drawn once before
        await Task.Delay(400);
        t3.ChatForQa(row, work.Take(1));
        cw.Open(t);
        await Task.Delay(500);
        stage.Put(all, new Point(ClipEdge, ClipEdge), () => Radii.Window);

        using var clip = Film(stage, dir, "chat");
        var input = Seen<TextBox>(all).Where(b => b.IsVisible).MaxBy(b => b.ActualWidth)!;
        await clip.Go(stage.Of(input, new Point(input.ActualWidth * .55, input.ActualHeight * .7)), 0.04);
        await clip.Hold(0.5);
        string ask = Said("새벽 로그의 에러를 시간대별로 세어서 CSV와 그림으로 만들어 줘", "Count last night's errors by the hour, as a CSV and a picture");
        await clip.Type(ask, text => input.Text = text, En ? 38 : 24);
        await clip.Hold(0.2);
        await clip.Go(Seen<SendKey>(all).First(k => k.IsVisible), 0.45);
        var reply = new ChatMessage { Role = "assistant", Text = "", Streaming = true, Status = Tr("생각하는 중…", "Thinking…") };
        await clip.Grab(() =>
        {
            input.Clear();
            t.Title = Said("새벽 로그 에러", "Errors last night");
            t.Updated = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            t.Messages.Add(new ChatMessage { Role = "user", Text = ask });
            t.Messages.Add(reply);
            if (!host.Chats.Threads.Contains(t)) host.Chats.Threads.Insert(0, t);
            cw.Open(t);
        });
        await clip.Hold(0.5);
        reply.Status = null;
        await Grow(clip, answer.Text, text =>
        {
            reply.Text = text;
            view.UpdateNow(t);
        });
        (reply.Streaming, reply.Files) = (false, answer.Files);
        cw.Open(t);
        await clip.Hold(1.9);
        check("the answer's files are cards", Seen<MadeFileCard>(all).Any(c => c.IsVisible));

        // a thread of T3's at work
        var line = Seen<SideRow>(all).First(r => r.IsVisible && Seen<TextBlock>(r).Any(b => b.Text == row.Title));
        await clip.Go(line, 0.55, 0.45);
        var thread = t3.ChatForQa(row, work.Take(1));
        await clip.Grab(() => cw.Open(thread));
        await clip.Hold(0.25);
        for (int n = 2; n <= work.Count; n++)
        {
            work[n - 1] = work[n - 1] with { Updated = work[n - 1].Status == "running" ? DateTime.UtcNow.AddSeconds(-BeganAgo) : work[n - 1].Updated };
            t3.ChatForQa(row, work.Take(n));
            view.UpdateNow(thread);
            await clip.Hold(work[n - 1].Type switch { "dynamic_tool" => 0.08, "assistant_message" => 0.5, "checkpoint" => 0.4, _ => 0.16 });
        }
        check("its command runs", Seen<RunningCard>(all).Any(c => c.IsVisible));
        double since = clip.Seconds;
        clip.Each = () => TellTime(all, BeganAgo + clip.Seconds - since);
        await clip.Hold(0.5);
        var fold = Seen<WorkFold>(all).First(f => f.IsVisible);
        await clip.Go(stage.Of(fold, new Point(fold.ActualWidth * .4, 20)), 0.5);
        await clip.Press();
        await clip.Hold(1.5);
        await Finish(clip, check);
        cw.Close();
    });

    /// How long the made-up command has run when it is first seen, in seconds.
    private const double BeganAgo = 72;

    /// The running command's time by the clip's clock, which the card itself reads off the PC's.
    private static void TellTime(FrameworkElement all, double seconds)
    {
        var (min, sec) = Math.DivRem((int)seconds, 60);
        foreach (var words in Seen<RunningCard>(all).SelectMany(Seen<TextBlock>).Where(b => b.Text.Contains(':') && char.IsAsciiDigit(b.Text[0]))) words.Text = $"{min}:{sec:00}";
    }
}
