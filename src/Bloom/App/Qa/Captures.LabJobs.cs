using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Threading;
using Bloom.Core;
using Bloom.Lab;
using Bloom.Ui;

namespace Bloom.App;

/// 디자인 실험실's own screens at 1240 × 796, off-screen, over the saved sessions of the data folder (nothing is sent and
/// nothing runs). `--qa-set labjobs`: each kind's result with something chosen on it, 모두 보기 and the narrow window, in
/// the dark default style; `labjobs-light` and `labjobs-glass`: the same results in light and in 글래스;
/// `labnew`: each kind's 새 작업, empty and with a picture in; `labfix`: Type QA moves a letter and measures again
/// with its engine; `labrecolour`: a colour of Extract Taste is given another hex and its pieces drawn again. Captures
/// `<lang>-lj-*.png`.
internal static partial class Captures
{
    private const double LabWidth = 1240, LabHeight = 796, LabNarrow = 900;

    private static Task LabJobScreens(Host host, Launcher w, string dir) => LabWindow(host, dir, "dark", async (cw, cap) =>
    {
        await LabResults(cw, cap, "");
        cw.StudioForQa.ShowHome(false);
        await cap("home");
        if (SavedJobs().GetValueOrDefault(LabKind.ImagePrompt) is not { } prompt) return;
        cw.CaptureLabMenuForQa(prompt, Path.Combine(dir, $"{(En ? "en" : "ko")}-lj-menu.png"));
        cw.Width = LabNarrow;
        await cap("home-narrow");
        cw.OpenSessionForQa(prompt);
        await cap("image-prompt-narrow");
    });

    private static Task LabJobLightScreens(Host host, Launcher w, string dir) => LabWindow(host, dir, "light", async (cw, cap) =>
    {
        await LabResults(cw, cap, "-light");
        cw.StudioForQa.ShowHome(false);
        await cap("home-light");
    });

    private static async Task LabJobGlassScreens(Host host, Launcher w, string dir)
    {
        string was = Settings.Current.UiStyle;
        Settings.Current.UiStyle = UiStyle.GlassKey;
        UiStyle.RaiseChanged();
        try
        {
            await LabWindow(host, dir, "dark", async (cw, cap) =>
            {
                await LabResults(cw, cap, "-glass");
                cw.StudioForQa.ShowHome(false);
                await cap("home-glass");
            });
        }
        finally
        {
            Settings.Current.UiStyle = was;
            UiStyle.RaiseChanged();
        }
    }

    private static Task LabNewScreens(Host host, Launcher w, string dir) => LabWindow(host, dir, "dark", async (cw, cap) =>
    {
        var saved = SavedJobs();
        foreach (var kind in Enum.GetValues<LabKind>())
        {
            cw.NewExperiment(kind);
            await cap($"new-{kind.Key()}");
            if (saved.GetValueOrDefault(kind) is not { Inputs.Count: > 0 } s) continue;
            cw.NewExperiment(kind, [Path.Combine(s.Folder, s.Inputs[0])]);
            await cap($"start-{kind.Key()}");
        }
    });

    /// labkinds: the four jobs from scratch in each look. No saved jobs, engine install or model needed.
    private static async Task LabKindScreens(Host host, Launcher w, string dir)
    {
        string was = Settings.Current.UiStyle;
        var jobs = Enum.GetValues<LabKind>().Select(KindResult).ToArray();
        try
        {
            foreach (var (style, theme) in DrawnLooks)
            {
                Settings.Current.UiStyle = style;
                UiStyle.RaiseChanged();
                await LabWindow(host, dir, theme, async (cw, cap) =>
                {
                    foreach (var s in jobs)
                    {
                        var kind = s.Kind;
                        Task Shot(string state) => cap($"{kind.Key()}-{state}-{style}-{theme}");
                        cw.NewExperiment(kind);
                        await Shot("start");
                        if (cw.LabViewForQa is TypeQaLabView type)
                        {
                            var install = new TypeQaInstallCard();
                            type.Stage.Cover(install);
                            install.Download()(.42);
                            await Shot("download");
                            type.FormForQa();
                            await Shot("form");
                        }
                        s.Status = LabStatus.Running;
                        s.Error = null;
                        LabChat.Of(s).NewRun();
                        var running = new QaChatView(s, cw);
                        var picture = new StudioPicture(Path.Combine(s.Folder, s.Inputs[0]));
                        var board = new StudioBoard { Id = "input", Name = s.Title, Width = picture.Width, Height = picture.Height, Picture = picture };
                        running.Stage.Canvas.Show([board], board);
                        cw.ShowViewForQa(running);
                        var step = LabChat.Of(s).Begin(kind switch
                        {
                            LabKind.Taste => TasteStage.Write.Name(),
                            LabKind.Frames => Tr("프레임 고르기", "Choose frame"),
                            LabKind.TypeQa => TasteStage.Measure.Name(),
                            _ => Tr("분석", "Analyze"),
                        }, s.Ai);
                        step.Entry.At = DateTime.UtcNow.AddSeconds(-37);
                        await Shot("running");
                        step.End(LabStatus.Done);
                        running.End();
                        cw.ShowViewForQa(LabViews.Create(s, cw));
                        await Shot("result");
                        if (cw.LabViewForQa is FramesView frames) await CheckFrameControls(frames);
                        if (kind is LabKind.Taste or LabKind.ImagePrompt)
                        {
                            ConfirmWindow.QaAnswer = window =>
                            {
                                SaveConfirm(window, Path.Combine(dir, $"{(En ? "en" : "ko")}-lj-{kind.Key()}-confirm-{style}-{theme}.png"));
                                return MessageBoxResult.Cancel;
                            };
                            try
                            {
                                if (cw.LabViewForQa is TasteView taste) taste.Again();
                                if (cw.LabViewForQa is ImagePromptView prompt) prompt.Again();
                            }
                            finally { ConfirmWindow.QaAnswer = null; }
                        }
                        var options = new Dictionary<string, string>(s.Options);
                        if (cw.LabViewForQa?.ChooseForQa() == true) await Shot("chosen");
                        if (cw.LabViewForQa is TypeQaLabView checks)
                        {
                            if (!AllIn<InvokeBorder>(checks.Properties!).Any(b => b.Child is System.Windows.Controls.Image && b.Focusable))
                                throw new InvalidOperationException("No keyboard stop for the evidence picture");
                            checks.SkipForQa();
                            await Shot("skipped");
                        }
                        if (kind == LabKind.Frames) s.Options = new(options.Where(k => !k.Key.StartsWith(FramesSettings.DraftPrefix, StringComparison.Ordinal)));
                        s.Status = LabStatus.Failed;
                        s.Error = Tr("AI가 답하지 않았습니다. 다시 시도하세요.", "The AI did not respond. Please try again.");
                        LabStore.Save(s);
                        cw.ShowViewForQa(LabViews.Create(s, cw));
                        if (cw.LabViewForQa?.Stage?.Canvas is { } canvas && canvas.Boards.FirstOrDefault(b => b.Content is PromptDrawBoard) is { Content: PromptDrawBoard draw } place)
                        {
                            draw.Say(null, s.Error);
                            canvas.Show(canvas.Boards, place);
                        }
                        await Shot("failed");
                        s.Options = options;
                    }
                });
            }
        }
        finally
        {
            Settings.Current.UiStyle = was;
            UiStyle.RaiseChanged();
        }
    }

    /// Exercise the same controls a screen reader sees on the made-up frame, then put the first draft back.
    private static async Task CheckFrameControls(FramesView view)
    {
        static FrameworkElement Called(DependencyObject root, string name) =>
            AllIn<FrameworkElement>(root).FirstOrDefault(e => e.IsVisible && AutomationProperties.GetName(e) == name &&
                UIElementAutomationPeer.CreatePeerForElement(e) is IInvokeProvider)
            ?? throw new InvalidOperationException($"No control named {name}");

        static Task Press(FrameworkElement control)
        {
            if (UIElementAutomationPeer.CreatePeerForElement(control) is not IInvokeProvider peer)
                throw new InvalidOperationException($"Cannot invoke {control.GetType().Name}");
            peer.Invoke();
            return Task.CompletedTask;
        }

        var back = Called(view.Properties, Tr("AI 첫 안으로 되돌리기", "Back to the AI's first draft"));
        var shadow = Called(view.Properties, Tr("그림자", "Shadow"));
        var dots = AllIn<InvokeBorder>(view.Properties).Where(b => b.Child is ColourSwatch).ToList();
        var first = FramesSettings.Read(view.Session.Options);
        if (back.IsEnabled || dots.Count != 8 || dots.Count(b => b.IsOn?.Invoke() == true) != 1)
            throw new InvalidOperationException("Unexpected starting draft or preset");
        await Press(shadow);
        await Press(dots[1]);
        await view.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        var changed = FramesSettings.Read(view.Session.Options);
        if (first.Shadow == changed.Shadow || dots[1].IsOn?.Invoke() != true || !back.IsEnabled)
            throw new InvalidOperationException("The frame controls did not change the draft");
        await Press(back);
        await view.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        if (back.IsEnabled || FramesSettings.Read(view.Session.Options) != first)
            throw new InvalidOperationException("The original draft was not restored");
    }

    private static LabSession KindResult(LabKind kind)
    {
        var s = LabStore.New(kind);
        s.Title = kind switch { LabKind.TypeQa => "Ribbon", LabKind.Frames => "Dashboard", LabKind.Taste => "Chart", _ => "Bars" };
        string file = Path.Combine(s.Folder, LabStore.InputsDir, s.Title + ".png");
        SavePng(kind == LabKind.TypeQa ? MadeUpPicture(620, 260, dc =>
            dc.DrawText(PageWords(s.Title, 148, FontWeights.SemiBold), new Point(62, 26))) : Dashboard(), file);
        s.Inputs.Add(Path.GetRelativePath(s.Folder, file));
        switch (kind)
        {
            case LabKind.TypeQa:
                string report = Path.Combine(s.Folder, LabStore.OutputsDir, "report.json");
                File.Copy(file, Path.Combine(s.Folder, LabStore.OutputsDir, "proof.png"));
                File.WriteAllText(report, """
                    {"findings":[
                      {"check":"I8","title":"선 맞춤","verdict":"수정","summary":"기준선에서 2 px 벗어난 글자가 있습니다.",
                       "evidence":[{"path":"proof.png","caption":"선 맞춤"}]},
                      {"check":"I7","title":"빈 면적","verdict":"확인 필요"},
                      {"check":"I3","title":"높이","verdict":"측정값"},
                      {"check":"I5","title":"획","verdict":"통과"}],
                     "skipped":[{"check":"I6","title":"바뀐 곳","reason":"두 버전이 아님"}]}
                    """);
                TypeQaSessionState.AddRound(s, 0, -1, report, file);
                break;
            case LabKind.Frames:
                var frame = new FramesSettings { Device = "macbook-pro-14", Background = "#DDE3EE" };
                frame.Write(s.Options);
                frame.Write(s.Options, FramesSettings.DraftPrefix);
                break;
            case LabKind.Taste:
                s.Options[TasteSources.OptionKey] = TasteSource.Picture.Key();
                File.WriteAllText(TasteFiles.Canvas(s), """<html><template id="chart" data-name="Dashboard"></template></html>""");
                File.WriteAllText(TasteFiles.Summary(s), """
                    {"colors":[{"hex":"#B4433F","role":"강조"},{"hex":"#9AA5B1","role":"막대"}],
                     "fonts":[{"family":"Segoe UI","weights":[400,600]}],"rules":["가장 큰 값에만 강조색을 씁니다."]}
                    """);
                string shots = Path.Combine(TasteFiles.Round(s, 1), TasteFiles.CheckDir);
                Directory.CreateDirectory(shots);
                File.Copy(file, Path.Combine(shots, "chart.png"));
                s.Results.Add(new LabResult(TasteFiles.IndexName, Path.GetRelativePath(s.Folder, TasteFiles.Canvas(s)), 0, null));
                break;
            case LabKind.ImagePrompt:
                s.Options["reference"] = s.Inputs[0];
                new ImagePromptDoc
                {
                    OneLine = "A quiet dashboard with a single red bar.",
                    Width = 640,
                    Height = 400,
                    Palette = [new("#ECEEF2", .76), new("#9AA5B1", .18), new("#B4433F", .06)],
                    Layers = [new("L0", "배경", "Cool gray #ECEEF2"), new("L1", "카드", "Three cards"),
                        new("L2", "", ""), new("L3", "그래프", "One red bar #B4433F", new LayerBox(.3, 3.5, 9.4, 6))],
                }.Save(s);
                s.Results.Add(new LabResult("prompt", ImagePromptDoc.RelativeFile, 0, null));
                string name = ImagePromptDrawer.NameOf(1);
                string drawing = Directory.CreateDirectory(Path.Combine(s.Folder, LabStore.RoundsDir, name)).FullName;
                File.Copy(file, Path.Combine(drawing, "drawing.png"));
                s.Results.Add(new LabResult(name, Path.Combine(LabStore.RoundsDir, name, "drawing.png"), 1, "Claude"));
                break;
        }
        s.Status = LabStatus.Done;
        LabStore.Save(s);
        return s;
    }

    /// Type QA's 옮기고 다시 재기 on the saved lettering: while the engine runs and with the new correction chosen.
    private static Task LabFixScreens(Host host, Launcher w, string dir) => LabWindow(host, dir, "dark", async (cw, cap) =>
    {
        if (SavedJobs().GetValueOrDefault(LabKind.TypeQa) is not { } job) return;
        cw.OpenSessionForQa(job);
        await cap("fix-before");
        if (cw.LabViewForQa is not TypeQaLabView view || !view.ChooseForQa()) return;
        view.MoveForQa();
        await cap("fix-running");
        for (int i = 0; i < 100 && view.Busy; i++) await Task.Delay(200);
        await cap("fix-after");
    });

    /// Extract Taste's chosen colour given another hex by hand: while the headless browser draws the pieces and after.
    private static Task LabRecolourScreens(Host host, Launcher w, string dir) => LabWindow(host, dir, "dark", async (cw, cap) =>
    {
        const string Other = "#F2A65A";
        if (SavedJobs().GetValueOrDefault(LabKind.Taste) is not { } job) return;
        cw.OpenSessionForQa(job);
        if (cw.LabViewForQa is not TasteView view || !view.ChooseForQa()) return;
        await cap("recolour-before");
        view.RecolourForQa(Other);
        await cap("recolour-running");
        for (int i = 0; i < 200 && view.Busy; i++) await Task.Delay(200);
        await cap("recolour-after");
    });

    /// The lab side of a window at LabWidth × LabHeight in `theme`, given to `shoot` with its way to take a picture.
    private static async Task LabWindow(Host host, string dir, string theme, Func<ChatWindow, Func<string, Task>, Task> shoot)
    {
        Settings.Current.LabOn = true;
        Settings.Save();
        Settings.Flush();
        Theme.Apply(theme);
        string l = En ? "en" : "ko";
        var cw = new ChatWindow(host, host.Chats.New()) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, ShowActivated = false, Width = LabWidth, Height = LabHeight };
        try
        {
            cw.Show();
            cw.ShowLab();
            await shoot(cw, async name =>
            {
                await Task.Delay(700);
                await cw.Dispatcher.InvokeAsync(() => cw.Capture(Path.Combine(dir, $"{l}-lj-{name}.png")), DispatcherPriority.ApplicationIdle);
            });
        }
        finally
        {
            cw.Close();
            Theme.Apply("dark");
        }
    }

    /// Each kind's saved result as it opens, and with the thing its frame has chosen.
    private static async Task LabResults(ChatWindow cw, Func<string, Task> cap, string tail)
    {
        var saved = SavedJobs();
        foreach (var kind in Enum.GetValues<LabKind>())
        {
            if (!saved.TryGetValue(kind, out var s)) continue;
            cw.OpenSessionForQa(s);
            await cap(kind.Key() + tail);
            if (cw.LabViewForQa?.ChooseForQa() != true) continue;
            await cap(kind.Key() + "-chosen" + tail);
        }
    }

    /// The finished session of each kind in the data folder with the most results.
    private static Dictionary<LabKind, LabSession> SavedJobs() => LabStore.All()
        .Where(s => s.Status == LabStatus.Done)
        .GroupBy(s => s.Kind)
        .ToDictionary(g => g.Key, g => g.OrderByDescending(s => s.Results.Count).First());
}
