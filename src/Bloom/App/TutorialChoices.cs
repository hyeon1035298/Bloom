using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Core;

namespace Bloom.App;

/// What the addons, notify and home pages hold until the finish flow applies it. Skipping or closing drops it.
internal sealed class TutorialChoices
{
    /// Page order of the add-on tiles; catalog ids not named here follow in catalog order.
    public static readonly string[] AddonOrder = ["pill-taskbar", "run-card", "memory-clean", "brightness", "keep-awake", "alt-tab-per-monitor"];
    public const string RunCard = "run-card";

    public bool AddonsShown { get; set; }             // the addons page is part of this run
    public List<string> AddonsListed { get; } = [];   // ids of the tiles shown, in page order
    public HashSet<string> Addons { get; } = [];      // ids switched on in the page
    public bool NotifyShown { get; set; }             // the notify page is part of this run
    public bool Notices { get; set; } = true;
    public bool Approve { get; set; }
    public bool Windows { get; set; }
    public bool T3Link { get; set; } = true;
    public string Click { get; set; } = "app";        // "app" | "taskbar"
    /// '모든 드라이브 빠르게 찾기' switched on in the home page: the finish installs the service (one UAC prompt).
    public bool AllDrives { get; set; }

    public bool Taskbar => Addons.Contains(Bloom.Addons.AddonProtocol.Id);

    /// The listed add-ons that were on when the pages started. The finish switches only what the page changed from
    /// this, so one switched in Settings meanwhile (the last page links there) is left as it was set.
    public HashSet<string> StartOn { get; } = [];

    /// The notification settings as they were saved when the pages started: the finish writes only the ones the pages
    /// changed, over what Settings may have set since.
    public sealed record Saved(bool Notices, bool Approve, bool Windows, bool T3Link, string Click);

    public Saved Start { get; private init; } = new(true, false, false, true, "app");

    private bool startingApprove;
    private bool approveMoved;

    /// The pages' starting state: what is on now. `on` says whether an add-on is switched on.
    public static TutorialChoices From(Settings s, IReadOnlyList<string> catalogIds, Func<string, bool> on, IReadOnlyList<string> run, TutorialEnv env)
    {
        var c = new TutorialChoices
        {
            AddonsShown = run.Contains(TutorialSteps.Addons),
            Notices = s.Notices,
            Approve = s.NoticeApprove,
            Windows = s.NoticeWindows,
            T3Link = s.T3Link,
            Click = s.NoticeClick == "taskbar" && on(Bloom.Addons.AddonProtocol.Id) ? "taskbar" : "app",
            Start = new(s.Notices, s.NoticeApprove, s.NoticeWindows, s.T3Link, s.NoticeClick),
        };
        c.startingApprove = c.Approve;
        c.Follow(catalogIds, on, run, env);
        return c;
    }

    /// The pages and the add-ons this PC has a use for: at the start, and again when an AI tool was installed while the
    /// pages are open. What was picked stays.
    public void Follow(IReadOnlyList<string> catalogIds, Func<string, bool> on, IReadOnlyList<string> run, TutorialEnv env)
    {
        NotifyShown = run.Contains(TutorialSteps.Notify);
        // known ids in page order, then the rest as the catalog gives them (OrderBy is stable)
        int Rank(string id) => Array.IndexOf(AddonOrder, id) is var i and >= 0 ? i : AddonOrder.Length;
        List<string> now = [.. catalogIds.Where(id => env.Claude || id != RunCard).OrderBy(Rank)];
        foreach (string id in now.Except(AddonsListed).Where(on))
        {
            Addons.Add(id);
            StartOn.Add(id);
        }
        AddonsListed.Clear();
        AddonsListed.AddRange(now);
    }

    /// The user moved the approve switch: it is theirs from here on.
    public void SetApprove(bool value)
    {
        Approve = value;
        approveMoved = true;
    }

    /// Called when the notify page is built: approve is preselected while run-card is picked and Claude Code is
    /// here (until the user moves it), and the click goes back to "app" without the taskbar add-on.
    public void Settle(TutorialEnv env)
    {
        if (!approveMoved) Approve = startingApprove || (Addons.Contains(RunCard) && env.Claude);
        if (!Taskbar) Click = "app";
    }
}
