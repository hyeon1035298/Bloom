using System.Collections.Generic;
using System.Linq;

namespace Bloom.Core;

/// The tutorial's pages by id: which of them a PC shows and which an existing user has yet to see.
internal static class TutorialSteps
{
    public const string Start = "start", Open = "open", Looks = "looks", Browser = "browser", Home = "home", Columns = "columns",
        Ai = "ai", Lab = "lab", Addons = "addons", Notify = "notify", Keys = "keys", Done = "done";

    /// `Columns` (홈 나누기) is the first run's only: a home kept before it stays as it was, so an update does not bring it.
    public static readonly string[] All = [Start, Open, Looks, Browser, Home, Columns, Ai, Lab, Addons, Notify, Keys, Done];
    /// What the first-run screens covered before the ids were recorded.
    public static readonly string[] Before = [Start, Open, Looks, Browser, Home, Ai, Done];
    /// Pages that can come back on their own after an update.
    public static readonly string[] Late = [Lab, Addons, Notify, Keys];

    /// What decides whether a page exists on this PC. `Lab`: 디자인 실험실 is switched on and an AI app it can run on
    /// was found (without one the page would describe something this PC cannot start).
    internal readonly record struct Has(bool Addons, bool Notifier, bool Lab);

    public static bool Applies(string id, Has has) => id switch { Addons => has.Addons, Notify => has.Notifier, Lab => has.Lab, _ => true };

    /// The whole tour, first run or "Bloom 둘러보기".
    public static List<string> Full(Has has) => [.. All.Where(id => Applies(id, has))];

    /// The pages an onboarded user has not seen and that apply here. Empty before the first run.
    public static List<string> Pending(bool? onboarded, IReadOnlyCollection<string>? seen, Has has) =>
        onboarded != true ? [] : [.. Late.Where(id => Applies(id, has) && seen?.Contains(id) != true)];

    /// What a start shows: the whole tour on a first run, otherwise only the pending pages.
    public static List<string> AtStart(bool? onboarded, IReadOnlyCollection<string>? seen, Has has) =>
        onboarded != true ? Full(has) : Pending(onboarded, seen, has);

    /// Every known id, plus ids a newer Bloom wrote.
    public static List<string> AllSeen(IReadOnlyCollection<string>? seen) => [.. All, .. (seen ?? []).Where(id => !All.Contains(id))];
}
