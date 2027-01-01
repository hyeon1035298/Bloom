using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Lab;

namespace Bloom.Ui;

/// 디자인 실험실 on the home (Core\Home.cs, App\Engine\Engine.HomeLab.cs): its block ("lab": the four experiments' start
/// buttons and the latest experiments of every kind) and one block per kind (a place to drop or paste that kind's input,
/// and its latest experiments). A start button, a drop or a paste opens a new experiment in the AI chat window's lab, a
/// listed one opens there as it was left.
internal static class LabHomeBlocks
{
    public const string Lab = "lab";
    private const string KindPrefix = "lab-";

    /// The latest experiments a block lists by default (홈 편집 changes it).
    public const int RecentCount = 3;

    /// A start button (Ui\Home\StartButton.cs): a new experiment of its kind.
    public sealed record Start(LabKind Kind);

    /// A kind block's drop row: files (Extract Taste: an address too) dropped on it, or pasted while it is selected, go
    /// to a new experiment of its kind.
    public sealed record Drop(LabKind Kind, double Height = LabRow.Top, bool Seat = true);

    /// What a kind block says it does, in 홈 편집's drawer (its name says which experiment).
    public static string About => Tr("파일을 끌어다 놓거나 붙여넣어 새 작업을 열고, 최근 작업을 봅니다", "Drop or paste to open a new job, plus recent ones");

    public static string Key(LabKind kind) => KindPrefix + kind.Key();

    /// The kind of a kind block's key; null for any other key (the "lab" block's too).
    public static LabKind? KindOf(string key) => key.StartsWith(KindPrefix, StringComparison.Ordinal) ? LabKinds.FromKey(key[KindPrefix.Length..]) : null;

    /// One of 디자인 실험실's blocks.
    public static bool Is(string key) => key == Lab || KindOf(key) is not null;

    private static IReadOnlyList<LabSession>? all; // the sessions as last read: read again once they change

    static LabHomeBlocks() => LabStore.Changed += () => all = null;

    /// The latest experiments of `kind` (null: every kind), newest first, at most `count`: those something was put in (a
    /// 새 작업 left empty is the chat window's own, LabStore.Untouched). Without `read`, only of what was read before:
    /// reading them also ends on disk the runs that were cut off.
    public static List<LabSession> Recent(LabKind? kind, int count, bool read = true)
    {
        if (read) all ??= LabStore.All();
        return all is null ? [] : Pick(all, kind, count);
    }

    /// Recent's choice among `sessions`.
    public static List<LabSession> Pick(IEnumerable<LabSession> sessions, LabKind? kind, int count) =>
        sessions.Where(s => (kind is null || s.Kind == kind) && !LabStore.Untouched(s)).OrderByDescending(s => s.Created).Take(Math.Max(0, count)).ToList();

    /// A listed experiment's name, as the lab's list names it.
    public static string Title(LabSession s) => s.Title.Length > 0 ? s.Title : Tr("제목 없는 작업", "Untitled job");

    /// Whether a kind block takes these dropped or pasted files: a picture (Type QA also a font, its screen tells which;
    /// Extract Taste a picture or a video).
    public static bool Takes(LabKind kind, IReadOnlyList<string> files) => kind switch
    {
        LabKind.Taste => files.Any(f => TasteMedia.Kind(f) is not null),
        LabKind.TypeQa => files.Count > 0, // a picture, a font, or two versions: its start panel sorts them out
        _ => files.Any(PictureFiles.IsPictureName),
    };

    /// Dropped or pasted text Extract Taste starts from: a web address written out with its scheme (TasteMedia.Address
    /// alone would take "name.txt" for a site, which pasted words should not be).
    public static string? Address(string? text) => text is not null && text.Contains("://", StringComparison.Ordinal) ? TasteMedia.Address(text) : null;
}
