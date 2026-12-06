using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Lab;

namespace Bloom.Ui;

/// The AI chat window's list on its lab side: the sessions by kind (in LabKind's order, kinds without one left out),
/// newest first under each. A session nothing was put in yet is not listed: it is the 새 실험 screen's, and the window
/// deletes it when that screen is left.
internal static class LabSideList
{
    public static bool Untouched(LabSession s) =>
        s.Status == LabStatus.New && s.Inputs.Count == 0 && s.Results.Count == 0 && s.Options.Count == 0 && s.Title.Length == 0;

    /// `hit`: a session's title passes the list's filter.
    public static List<(LabKind Kind, List<LabSession> Sessions)> Groups(IEnumerable<LabSession> all, Func<LabSession, bool> hit)
    {
        var shown = all.Where(s => !Untouched(s) && hit(s)).ToList();
        var groups = new List<(LabKind, List<LabSession>)>();
        foreach (var kind in Enum.GetValues<LabKind>())
        {
            var inside = shown.Where(s => s.Kind == kind).OrderByDescending(s => s.Created).ToList();
            if (inside.Count > 0) groups.Add((kind, inside));
        }
        return groups;
    }
}
