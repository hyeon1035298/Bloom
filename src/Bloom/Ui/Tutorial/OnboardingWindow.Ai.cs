using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Bloom.Addons;
using Bloom.Ai;
using Bloom.App;
using Bloom.Core;

namespace Bloom.Ui;

/// The tutorial's AI page: the tools with what is missing to install, the one that answers when there are several, and the
/// link to T3 Code where it is on this PC.
/// An installation goes on when the page or the window is left.
internal sealed partial class OnboardingWindow
{
    private const string AskAi = "cmd:ai"; // the home's tile for the AI chat

    private readonly HashSet<string> toInstall = []; // the tools ticked, by kind
    private bool ticksMoved, askAiMoved; // the user's own from here on: the ticks, the home's tile

    private void Ais(StackPanel page)
    {
        // somebody who put the AI chat on the home of a PC without one wants it
        if (!ticksMoved)
        {
            toInstall.Clear();
            if (!env.AnyProvider && picked.Contains(AskAi)) toInstall.UnionWith(setup.Tools.Select(t => t.Kind));
        }
        SettleProvider();
        page.Children.Add(TutorialParts.Header(Tr("AI 도구", "AI Tools"), setup.Tools.Any(t => t.Path is null)
            ? Tr("본인 계정으로 채팅하고 번역합니다. 없어도 다른 기능은 모두 쓸 수 있습니다.", "Chat and translate with your own account. Everything else in Bloom works without one.")
            : Tr("이 PC에 있는 도구로 채팅하고 번역합니다.", "Chat and translate with the tools on this PC.")));
        var list = Under(new SetupList(host, setup, toInstall), 18);
        list.Ticked += () =>
        {
            ticksMoved = true;
            FooterFollows(); // the main step is the list's button while something is ticked
        };
        list.Started += () =>
        {
            if (!askAiMoved) picked.Add(AskAi);
            FooterFollows();
        };
        page.Children.Add(list);
        var s = Settings.Current;
        var providers = env.Providers;
        bool several = providers.Count > 1 && providers.Contains(s.AiProvider);
        if (several)
        {
            var choice = Choice(new Segmented(providers.Select(p => (p, ChatSides.KindName(p), (FrameworkElement?)AiMark.Of(p))), s.AiProvider), v =>
            {
                s.AiProvider = s.TranslateProvider = v;
                Settings.Save();
            });
            page.Children.Add(Under(new ThumbRow(TutorialArt.For(TutorialScene.ThumbChat, 64, 38), Tr("AI 채팅과 번역", "AI Chat and Translation"), null, choice), 12));
        }
        if (env.T3) page.Children.Add(Under(T3Row(), several ? 6 : 12));
    }

    /// T3 Code 연결, on this page as among the AI settings; a run without the page has it with the notices. The last button
    /// applies it.
    private ThumbRow T3Row() => ThumbRow.Switched(TutorialArt.For(TutorialScene.ThumbT3, 64, 38), Tr("T3 Code 연결", "T3 Code Connection"),
        Tr("카드와 AI 채팅에서 T3 Code 작업에 답하고 멈춥니다", "Reply to and stop T3 Code tasks from cards and AI Chat"), Choices.T3Link, v => Choices.T3Link = v);

    /// Something ticked waits for the list's button, so that is the page's main step.
    private bool AiWaiting => StepId == TutorialSteps.Ai && SetupList.Waiting(setup, toInstall).Count > 0;

    /// An AI named in the settings that is neither here nor on its way gives way to the first one that is here: a chat with
    /// it could only fail. An API stays, as it needs no tool.
    private void SettleProvider()
    {
        var s = Settings.Current;
        var here = env.Providers;
        if (here.Count == 0) return;
        bool Stays(string p) => p == "api" || here.Contains(p) || setup.Tools.Any(t => t.Kind == p && (t.Busy || toInstall.Contains(p)));
        if (Stays(s.AiProvider) && Stays(s.TranslateProvider)) return;
        if (!Stays(s.AiProvider)) s.AiProvider = here[0];
        if (!Stays(s.TranslateProvider)) s.TranslateProvider = here[0];
        Settings.Save();
    }

    /// A tool that was installed while the window is open counts from then on: the pages that need one join the run, and
    /// the page shown takes it up. The rows follow their tools themselves.
    private void SetupChanged(SetupTool row)
    {
        if (row.Progress is not null) return;
        var now = row.Path is null || row.State is SetupState.Looking ? env : env.With(row.Kind);
        if (now != env)
        {
            env = now;
            if (!UpdateOnly)
            {
                string at = StepId;
                ids.Clear();
                ids.AddRange(TutorialSteps.Full(env.Has));
                step = ids.IndexOf(at);
                Choices.Follow(Catalog(), AddonOn, ids, env);
            }
            if (StepId is TutorialSteps.Ai or TutorialSteps.Addons or TutorialSteps.Notify)
            {
                Go(step);
                return;
            }
        }
        FooterFollows();
    }

    private static List<string> Catalog() => [.. AddonHub.All.Where(a => !a.User).Select(a => a.Id)];

    private static bool AddonOn(string id) => AddonHub.All.Any(a => a.Id == id && a.On);
}
