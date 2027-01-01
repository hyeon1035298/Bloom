using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using Bloom.Core;
using Bloom.Music;
using Bloom.Ui;

namespace Bloom.App;

/// clip-…: the frames of 바뀐 점's moving pictures (ClipRecorder), each in a folder of its own, <name>-<lang>. Run with --demo and a
/// new data folder, the desktop's picture in BLOOM_QA_GLASS_BACK. The sample's words are the picture's, not the app's: no Tr.
internal static partial class Captures
{
    /// How far a window stands from the edge of the picture, in dip.
    private const double ClipEdge = 24;

    private static string Said(string ko, string en) => En ? en : ko;

    /// The launcher, `wide` by `high`, alone on the desktop, which is `more` wider for what comes beside it.
    private static ClipStage LauncherStage(Launcher w, double wide, double high, double more = 0)
    {
        (w.Width, w.Height) = (wide, high);
        var stage = new ClipStage(wide + more + 2 * ClipEdge, high + 2 * ClipEdge, BackPicture("dark"));
        stage.Put(w.FrameForQa, new Point(ClipEdge + more / 2, ClipEdge), () => Radii.Window);
        return stage;
    }

    /// A clip of `stage`. A running timer goes by the clip's clock, not the PC's, on which a picture takes longer.
    private static ClipRecorder Film(ClipStage stage, string dir, string name)
    {
        var clip = new ClipRecorder(stage, Path.Combine(dir, $"{name}-{(En ? "en" : "ko")}"));
        var running = Timers.Waiting.Where(t => t.Kind == "timer").Select(t => (Timer: t, t.Left, Whole: t.Due - t.Started)).ToList();
        clip.Each = () =>
        {
            foreach (var (timer, left, whole) in running)
            {
                timer.Due = DateTimeOffset.UtcNow.AddSeconds(left.TotalSeconds - clip.Seconds).ToUnixTimeMilliseconds();
                timer.Started = timer.Due - whole;
            }
        };
        return clip;
    }

    /// What is called `name` in the window `root` is all of, the last one that is seen.
    private static InvokeBorder Called(FrameworkElement root, string name) => Seen<InvokeBorder>(root).Last(b => b.IsVisible && AutomationProperties.GetName(b) == name);

    private static InvokeBorder Called(Launcher w, string name) => Called(w.FrameForQa, name);

    private static void Invoke(UIElement el) => ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(el).GetPattern(PatternInterface.Invoke)!).Invoke();

    /// Ends the clip, and says whether it is short enough with its end (WhatsNewPictureTests).
    private static async Task Finish(ClipRecorder clip, Action<string, bool> check, double fade = 0.4)
    {
        double whole = clip.Seconds + fade;
        check($"it is {whole:0.0} s long", whole is > 5 and < 15);
        await clip.End(fade);
    }

    /// `text` comes in a few words at a time, `put` being told what is there so far. It never stops inside a bold run or a row of
    /// a table, which would show as they are written.
    private static async Task Grow(ClipRecorder clip, string text, Action<string> put)
    {
        bool Whole(int end)
        {
            if (end == text.Length) return true;
            bool row = text[text.LastIndexOf('\n', end - 1) + 1] == '|';
            return text[end] is ' ' or '\n' && text[end - 1] is not (' ' or '\n') && text[..end].Split("**").Length % 2 == 1
                && (!row || text[end] == '\n' && !text.AsSpan(end).StartsWith("\n| -"));
        }
        foreach (int end in Enumerable.Range(1, text.Length).Where(Whole))
        {
            put(text[..end]);
            await clip.Hold(0.08);
        }
    }

    private static void ClipNotes()
    {
        foreach (var note in Notes.Ordered.ToList()) Notes.Delete(note);
        foreach (string text in new[]
        {
            Said("장보기\n- 우유\n- 계란\n- 식빵", "Groceries\n- milk\n- eggs\n- bread"),
            Said("읽을 책\n이번 달에 두 권", "Books to read\nTwo this month"),
            Said("여행 아이디어\n제주 3박, 렌터카", "Trip ideas\nThree nights, rent a car"),
            Said("금요일 회의\n견적서 다시 보내기, 일정 확정", "Friday meeting\nSend the quote again, fix the dates"),
        })
            Notes.New(text);
    }

    private static MediaNow ClipSong => new("Spotify.exe", Said("새벽 산책", "Morning Walk"), Said("데모 테이프", "Demo Tape"), MediaStatus.Playing,
        TimeSpan.FromSeconds(74), TimeSpan.FromSeconds(212), true, true, true, false);
}
