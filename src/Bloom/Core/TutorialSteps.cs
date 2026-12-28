using System.Collections.Generic;
using System.Linq;

namespace Bloom.Core;

/// The tutorial's pages by id: which of them a PC shows and which an existing user has yet to see.
internal static class TutorialSteps
{
    public const string Start = "start", Open = "open", Looks = "looks", Home = "home", Ai = "ai", Lab = "lab", Addons = "addons",
        Notify = "notify", Keys = "keys", Done = "done";

    public static readonly string[] All = [Start, Open, Looks, Home, Ai, Lab, Addons, Notify, Keys, Done];
    /// What the first-run screens covered before the ids were recorded.
    public static readonly string[] Before = [Start, Open, Looks, Home, Ai, Done];
    /// Pages that can come back on their own after an update.
    public static readonly string[] Late = [Lab, Addons, Notify, Keys];
    /// Pages that only tell and set nothing: an update's run has them, the tour stays short without them. The keys are on
    /// the tour's last page.
    private static readonly string[] Told = [Lab, Keys];

    /// What decides whether a page exists on this PC. `Lab`: 디자인 실험실 is switched on and an AI app it can run on
    /// was found (without one the page would describe something this PC cannot start).
    internal readonly record struct Has(bool Addons, bool Notifier, bool Lab);

    public static bool Applies(string id, Has has) => id switch { Addons => has.Addons, Notify => has.Notifier, Lab => has.Lab, _ => true };

    /// The whole tour, first run or "Bloom 둘러보기".
    public static List<string> Full(Has has) => [.. All.Where(id => Applies(id, has) && !Told.Contains(id))];

    /// The pages asked for that apply here, in the tour's order. A window always has a page: the keys are every PC's.
    public static List<string> Only(IReadOnlyCollection<string> ids, Has has) => All.Where(id => ids.Contains(id) && Applies(id, has)).ToList() is { Count: > 0 } run ? run : [Keys];

    /// The pages an onboarded user has not seen and that apply here. Empty before the first run.
    public static List<string> Pending(bool? onboarded, IReadOnlyCollection<string>? seen, Has has) =>
        onboarded != true ? [] : [.. Late.Where(id => Applies(id, has) && seen?.Contains(id) != true)];

    /// What a start shows: the whole tour on a first run, otherwise only the pending pages.
    public static List<string> AtStart(bool? onboarded, IReadOnlyCollection<string>? seen, Has has) =>
        onboarded != true ? Full(has) : Pending(onboarded, seen, has);

    /// Every known id, plus ids a newer Bloom wrote.
    public static List<string> AllSeen(IReadOnlyCollection<string>? seen) => [.. All, .. (seen ?? []).Where(id => !All.Contains(id))];
}
