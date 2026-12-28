using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using Disk = System.IO.File;

namespace Bloom.Core;

/// Page one is the home in settings. Another version can read and then save it without losing the others.
/// A leaf is a snapshot, never the list being edited. Each edit replaces just its own leaf.
internal static class HomeBook
{
    public sealed record Leaf(string Name, PreviousHome Layout, PreviousHome? Previous = null);

    public sealed record Book
    {
        public string? First { get; init; }
        public Leaf[] Others { get; init; } = [];
        public int Chosen { get; init; }
    }

    private static Book? saved;
    private static Book? persisted;
    private static HomeState? awaitingFirst;
    private static string? folder;
    private static HomeState? page;

    internal const string File = "home-pages.json";
    private static string FileName => Paths.In(File);
    private static string PendingFile => FileName + ".pending";

    // A move changes the book and the first page in settings. Only the pair between the two
    // writes needs repair. Neither a later edit nor an import is a reason to replay an old move.
    internal sealed record Pending(string BookHash, Book Next, string? FirstHash);

    private static string Stamp<T>(T value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value, Json.Options)));
    private static string Stamp(HomeState state) => Stamp(PreviousHome.Of(state, 0, 0));

    internal static bool Stage(Book expected, Book next, HomeState? whenFirst) =>
        Json.Save(PendingFile, new Pending(Stamp(expected), next, whenFirst is null ? null : Stamp(whenFirst)));

    private static void Retire()
    {
        try { Disk.Delete(PendingFile); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Error("home pages cleanup", e); }
    }

    private static Book Recover(Book book)
    {
        if (!Disk.Exists(PendingFile) || Json.IsBlocked(FileName)) return book;
        try
        {
            var pending = Json.Deserialize<Pending>(Json.ReadRetrying(() => Disk.ReadAllBytes(PendingFile)), Json.StoreOptions);
            if (pending is not { Next.Others: not null } || !pending.Next.Others.All(Valid)
                || pending.Next.Chosen < 0 || pending.Next.Chosen > pending.Next.Others.Length) return book;
            if (pending.FirstHash is not null && Json.IsBlocked(Paths.In("settings.json"))) return book;
            string current = Stamp(book);
            if (pending.BookHash != current && Stamp(pending.Next) != current)
            {
                // A different book arrived while a write was held. Keep the pending edit beside it.
                if (!StoreIssue.KeepBroken(PendingFile)) return book;
            }
            else if (pending.BookHash == current && (pending.FirstHash is null || pending.FirstHash == Stamp(HomeState.First())))
            {
                if (!Write(pending.Next))
                {
                    if (pending.FirstHash is not null) awaitingFirst = HomeState.First();
                    return pending.Next;
                }
                book = pending.Next;
            }
            Retire();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Error("home pages recovery", e);
            StoreIssue.Report(PendingFile);
        }
        return book;
    }

    internal static bool Valid(Leaf? leaf) => leaf is { Layout.Blocks: not null, Name.Length: > 0 };

    /// Import can replace the book in the same folder. Read it again on the next use or right away during editing.
    internal static void Reload()
    {
        saved = persisted = null;
        awaitingFirst = null;
        page = null;
        folder = null;
        // A backup can run before the first opening of the launcher.
        if (Paths.Data.Length > 0 && Disk.Exists(PendingFile)) _ = Kept;
        // An import can replace the other pages while the visible one looks the same. A step from the
        // old book would restore all of them, so start the open edit again on the newly loaded book.
        if (HomeHistory.Start is not null) HomeHistory.Begin();
    }

    internal static void Flush()
    {
        if (folder != Paths.Data || saved is null) return;
        if (page is not null) Save(retry: true);
        else if (Json.Unwritten(FileName)) Write(saved); // a refused page change left the first page open
    }

    public static Book Kept
    {
        get
        {
            if (saved is not null && folder == Paths.Data) return saved;
            folder = Paths.Data;
            var book = folder.Length > 0 ? Json.Load<Book>(FileName) : new Book();
            Leaf[] others = [.. (book.Others ?? []).Where(Valid)];
            persisted = book with { Others = others, Chosen = Math.Clamp(book.Chosen, 0, others.Length) };
            saved = folder.Length > 0 ? Recover(persisted) : persisted;
            page = saved.Chosen == 0 ? null : saved.Others[saved.Chosen - 1].Layout.State();
            return saved;
        }
    }

    public static int Count => Kept.Others.Length + 1;
    public static int At => Kept.Chosen;
    public static HomeState? Current => At == 0 ? null : page;
    public static string Name(int n) => n == 0 ? Kept.First ?? Tr("홈", "Home") : Kept.Others[n - 1].Name;
    public static IEnumerable<int> Numbers => Enumerable.Range(0, Count);

    public static PreviousHome? Previous
    {
        get => At == 0 ? Settings.Current.PreviousHome : Kept.Others[At - 1].Previous;
        set
        {
            if (At == 0) Settings.Current.PreviousHome = value;
            else Write(WithLeaf(At, Kept.Others[At - 1] with { Previous = value }));
        }
    }

    public static void Save(bool retry = false)
    {
        if (Current is not { } state) return;
        var leaf = Kept.Others[At - 1];
        // The current page was already edited in place. Keep its snapshot for undo and the next write even
        // while the file is held. A move into another page, in contrast, must fail without changing that page.
        if (!state.Same(leaf.Layout.State())) saved = WithLeaf(At, leaf with { Layout = PreviousHome.Of(state, 0, 0) });
        else if (!retry || !Json.Unwritten(FileName)) return;
        if (!Write(Kept) && persisted is not null && !Json.IsBlocked(FileName)) Stage(persisted, Kept, awaitingFirst);
    }

    private static Book WithLeaf(int n, Leaf value)
    {
        Leaf[] leaves = [.. Kept.Others];
        leaves[n - 1] = value;
        return Kept with { Others = leaves };
    }

    private static bool Write(Book book, bool moving = false)
    {
        if (folder is not { Length: > 0 }) return false;
        bool retry = !moving && Json.Unwritten(FileName);
        if (!SaveBook(book)) return false;
        if (retry) Retire();
        awaitingFirst = null;
        saved = persisted = book;
        return true;
    }

    private static bool SaveBook(Book book)
    {
        if (awaitingFirst is not { } receiver) return Json.Save(FileName, book);
        // A different writer may have put the first page back before the retry. Keep the
        // receiving file open until the matching source removal has actually been published.
        try
        {
            using var file = Disk.OpenRead(Paths.In("settings.json"));
            return JsonSerializer.Deserialize<Settings>(file, Json.StoreOptions) is { } stored
                && receiver.Same(HomeState.First(stored)) && Json.Save(FileName, book);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Error("home pages retry", e);
            return false;
        }
    }

    /// Prepare both pages without saving a half-removed group or changing a failed move's source.
    public static bool Move(int n, HomeState target, Action remove)
    {
        int from = At;
        var source = Copy(from);
        Home.As(source, () => { remove(); return true; });
        var next = Kept with { Others = [.. Kept.Others] };
        void Set(int index, HomeState value)
        {
            if (index > 0) next.Others[index - 1] = next.Others[index - 1] with { Layout = PreviousHome.Of(value, 0, 0) };
        }
        Set(from, source);
        Set(n, target);
        if (from != 0 && n != 0) return Restore(next);
        return MoveAcross(next, n == 0 ? target : source, HomeState.First(), n == 0);
    }

    internal static bool MoveAcross(Book next, HomeState first, HomeState before, bool toFirst)
    {
        Flush();
        if (Json.IsBlocked(FileName) || Json.Unwritten(FileName) || Json.IsBlocked(Paths.In("settings.json"))) return false;
        var old = Kept;
        // When settings receive, finish removing the source on restart. When they give, undo
        // the duplicate if the old first page is still on disk. The receiver always lands first.
        if (toFirst)
        {
            if (!Stage(old, next, first)) return false;
            if (!ReceiveFirst(first, before)) { Retire(); return false; }
            if (!Write(next, moving: true))
            {
                saved = next;
                // A rollback or another instance can restore the first page before the book is
                // writable. Even a later retry of this edit must still require the receiver.
                awaitingFirst = first.Copy();
            }
            else Retire();
        }
        else
        {
            Settings.Flush();
            if (Json.Unwritten(Paths.In("settings.json")) || !Stage(next, old, before)) return false;
            if (!Write(next, moving: true)) { Retire(); return false; }
            if (!ReceiveFirst(first, before))
            {
                if (Write(old, moving: true)) Retire();
                else saved = old;
                return false;
            }
            Retire();
        }
        page = At == 0 ? null : next.Others[At - 1].Layout.State();
        return true;
    }

    /// Restore the page list together with the page in settings, including a move between them.
    public static bool Restore(Book book)
    {
        if (ReferenceEquals(book, Kept)) return true;
        if (!Write(book)) return false;
        page = At == 0 ? null : book.Others[At - 1].Layout.State();
        return true;
    }

    public static void Show(int n)
    {
        if (n == At || n < 0 || n >= Count) return;
        HomeHistory.Follow(); // check the page being left before Turned takes the next one as its starting point
        if (Restore(Kept with { Chosen = n })) HomeHistory.Turned();
    }

    public static void Rename(string name)
    {
        name = name.Trim();
        if (name.Length == 0 || name == Name(At)) return;
        if (At == 0) Write(Kept with { First = name });
        else Write(WithLeaf(At, Kept.Others[At - 1] with { Name = name }));
    }

    public static void Add()
    {
        int n = Count + 1;
        string label;
        do
        {
            label = Tr($"{n}쪽", $"Page {n}");
            n++;
        }
        while (Numbers.Any(i => Name(i) == label));
        var blocks = Home.Ordered(null);
        foreach (var w in blocks) (w.On, w.Span) = (false, null);
        var blank = new HomeState(blocks, 1, 0.5, null);
        var leaf = new Leaf(label, PreviousHome.Of(blank, 0, 0));
        Restore(Kept with { Chosen = Count, Others = [.. Kept.Others, leaf] });
    }

    public static void Close()
    {
        if (At == 0) return;
        Restore(Kept with { Chosen = At - 1, Others = [.. Kept.Others.Where((_, i) => i != At - 1)] });
    }

    public static HomeState Copy(int n) => n == 0 ? HomeState.First() : Kept.Others[n - 1].Layout.State();

    /// A move must reach settings before its source is removed from the other file. A failed flush can
    /// be retried by the saver, so restore the old page in memory as well.
    internal static bool ReceiveFirst(HomeState state, HomeState before)
    {
        string file = Paths.In("settings.json");
        if (Json.IsBlocked(file)) return false;
        state.PutFirst();
        Settings.Flush();
        if (!Json.Unwritten(file)) return true;
        before.PutFirst();
        return false;
    }

    public static bool Put(int n, HomeState state)
    {
        if (n == 0)
        {
            if (At != 0) return ReceiveFirst(state, HomeState.First());
            state.PutFirst();
            return true;
        }
        if (!Write(WithLeaf(n, Kept.Others[n - 1] with { Layout = PreviousHome.Of(state, 0, 0) }))) return false;
        if (n == At) page = state;
        return true;
    }
}
