using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;
using Bloom.Core;
using Microsoft.Win32;

namespace Bloom.Search;

/// What Windows' own search finds of its settings: every page of the Settings app, what stands on them, and what is left of
/// the control panel ("uac" finds 사용자 계정 컨트롤 설정 변경). Windows keeps a list for that search, named and worded in its
/// own language. SystemItems has by hand what is asked for most; this adds the rest below it.
internal static partial class WindowsSettings
{
    /// One thing to set. `Words`: its name, what else it is asked for by and its name's first consonants, lower case, each
    /// word once and after a space. `On`: the page it stands on, empty for a page itself, OnPanel for the control panel's,
    /// OnUnnamed where the list has no name for the page.
    internal sealed record Line(string Id, string Title, string Words, string Target, string Args, string On);

    /// What Windows' list is made of by `Read`: its words in the PC's language, a file and a registry value of this PC.
    internal sealed record Pc(Func<string, string?> Say, Func<string, bool> HasFile, Func<string, string?, string?> Value);

    /// At most this many among the results, so that a word many settings share leaves room for the rest.
    private const int Most = 3;

    private const int ResourceChars = 4096;

    /// From this many letters on: one alone begins a word of nearly every line.
    private const int LeastTyped = 2;

    /// Below the apps and the hand-written pages of the same score.
    private const int Below = 30;

    /// Matcher's scale: a word it is also asked for by, typed whole; several typed words that all stand in its name, or not
    /// all of them; the beginning of one, where the troubleshooters stay too.
    private const int WholeWord = 700, AllInName = 660, SomeInName = 620, WordStart = 600;

    private const string OnPanel = "*", OnUnnamed = "-";
    internal const string IdStart = "set:win:";

    private static volatile Line[] lines = [];
    private static int asked;

    /// Reads the list once, off the UI thread; `ready` is called there when it can be searched.
    public static void Load(Action ready)
    {
        if (Interlocked.Exchange(ref asked, 1) != 0) return;
        _ = Task.Run(() =>
        {
            try
            {
                if (Newest() is not { } file) return;
                string stamp = Stamp(file);
                var all = Kept(stamp);
                if (all is null)
                {
                    using var xml = File.OpenText(file);
                    // Windows returns thousands of labels, one at a time. Reuse one native output buffer
                    // for the read; keep only the characters that belong to each label.
                    var text = new char[ResourceChars];
                    Keep(stamp, all = Read(xml, new(given => Say(given, text), File.Exists, Value)));
                }
                lines = [.. NotByHand(all)];
                Log.Write($"windows settings: {lines.Length}");
                ready();
            }
            catch (Exception e)
            {
                Log.Error("windows settings", e); // the hand-written ones are there still
            }
        });
    }

    /// The best for what is typed, by Matcher's scale. None while the list is still being read.
    public static IEnumerable<(SysEntry Entry, int Score)> Find(Query q) => Best(lines, q).Select(found => (Entry(found.Line), found.Score));

    public static SysEntry? Find(string id) =>
        id.StartsWith(IdStart, StringComparison.Ordinal) && Array.Find(lines, l => l.Id == id) is { } line ? Entry(line) : null;

    /// What else stands on the page of the Settings app that `shown` opens, in the order Windows lists it.
    public static IEnumerable<SysEntry> Beside(SysEntry shown) =>
        lines.Where(l => l.Target == shown.Target && l.On is not ("" or OnPanel) && l.Title != shown.Title).Select(Entry);

    private static SysEntry Entry(Line l) => new()
    {
        Id = l.Id,
        Title = l.Title,
        // the page by the name it has among Bloom's own, where it is there
        Subtitle = l.On == OnPanel ? Tr("제어판", "Control Panel") : l.On is "" or OnUnnamed ? Tr("Windows 설정", "Windows Settings") : SystemItems.All.Find(e => e.Target == l.Target)?.Title ?? l.On,
        Kind = "setting",
        Target = l.Target,
        Args = l.Args.Length > 0 ? l.Args : null,
        Icon = l.On != OnPanel ? null : OwnWindow(l.Target) ? l.Target : Panel,
    };

    // ── the search ──────────────────────────────────────────────────────────────────────────────
    internal static List<(Line Line, int Score)> Best(Line[] all, Query q)
    {
        if (all.Length == 0 || q.Compact.Length < LeastTyped) return [];
        var typed = q.Lower.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => new Typed(w)).ToArray();
        var found = new Dictionary<(string, string), (Line Line, int Score, bool Named)>();
        foreach (var l in all)
        {
            var (score, named) = Score(q, typed, l);
            if (score <= 0) continue;
            // of what opens the same place one: the page itself where its name has what was typed, else the best
            bool page = named && l.On.Length == 0;
            if (found.TryGetValue((l.Target, l.Args), out var other))
            {
                bool otherPage = other.Named && other.Line.On.Length == 0;
                if (page != otherPage ? otherPage : InOrder((other.Line, other.Score), (l, score)) <= 0) continue;
            }
            found[(l.Target, l.Args)] = (l, score, named);
        }
        var best = found.Values.Select(f => (f.Line, f.Score)).ToList();
        best.Sort(InOrder);
        return best.Count > Most ? best.GetRange(0, Most) : best;
    }

    /// The higher score first, and of equal ones the shorter name: it says the least beside what was typed.
    private static int InOrder((Line Line, int Score) x, (Line Line, int Score) y) =>
        y.Score != x.Score ? y.Score.CompareTo(x.Score) : x.Line.Title.Length.CompareTo(y.Line.Title.Length);

    /// `Named`: its own name has what was typed.
    private static (int Score, bool Named) Score(Query q, Typed[] typed, Line l)
    {
        foreach (var w in typed)
            if (!w.Begins(l.Words)) return default;
        int name = Matcher.Score(q, new MatchTarget(l.Title)) - Below;
        bool named = name >= Matcher.AtStart - Below;
        if (Repairs(l)) return (WordStart, named);
        if (named) return (name, true);
        if (typed.Length == 1) return (typed[0].Is(l.Words) ? WholeWord : WordStart, false);
        string title = Words(l.Title, []);
        int inName = typed.Count(w => w.Begins(title));
        return (inName == typed.Length ? AllInName : inName > 0 ? SomeInName : 0, false);
    }

    /// One of Windows' troubleshooters, long sentences that begin with every word there is ("소리 녹음 문제를 찾아 해결합니다").
    private static bool Repairs(Line l) => l.Target.EndsWith(@"\msdt.exe", StringComparison.OrdinalIgnoreCase) || l.Target.StartsWith("ms-contact-support:", StringComparison.Ordinal);

    /// A typed word as it is looked for in Line.Words: as it stands, without what its last syllable has still to give to the
    /// next one ("마웃" on the way to 마우스, "사용ㅈ" to 사용자), and by its keys when it was typed in the Korean mode ("ㅕㅁㅊ").
    private sealed class Typed
    {
        private readonly string word;
        private readonly string? open, keys;

        public Typed(string text)
        {
            word = " " + text;
            if (!Hangul.HasHangul(text)) return;
            keys = " " + Hangul.Keys(text);
            char last = text[^1];
            int final = Hangul.IsSyllable(last) ? (last - '가') % 28 : 0;
            if (final > 0) open = word[..^1] + (char)(last - final);
            else if (Hangul.IsCompatJamo(last) && text.Length > 1 && Hangul.IsSyllable(text[^2])) open = word[..^1];
        }

        public bool Begins(string words) => words.Contains(word, StringComparison.Ordinal)
            || open is not null && words.Contains(open, StringComparison.Ordinal) || keys is not null && words.Contains(keys, StringComparison.Ordinal);

        /// One of `words` whole.
        public bool Is(string words) => Whole(word, words) || keys is not null && Whole(keys, words);

        private static bool Whole(string w, string words) => words.Contains(w + " ", StringComparison.Ordinal) || words.EndsWith(w, StringComparison.Ordinal);
    }

    // ── Windows' list ───────────────────────────────────────────────────────────────────────────
    private static readonly string System32 = Environment.SystemDirectory;
    private static readonly string Panel = Path.Combine(System32, "control.exe");

    /// Windows has the list in several forms, one for each set of features it may switch on: the one that says which addresses
    /// lie on a page before the others, as it knows pages PageAddresses does not.
    private static string? Newest()
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"ImmersiveControlPanel\Settings");
        if (!Directory.Exists(dir)) return null;
        return Directory.GetFiles(dir, "AllSystemSettings_*.xml").OrderByDescending(f => File.ReadLines(f).Take(40).Any(l => l.Contains("<PolicyIds>", StringComparison.Ordinal)))
            .ThenByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
    }

    /// Every line of Windows' list that this PC can open.
    internal static List<Line> Read(TextReader xml, Pc pc)
    {
        var addresses = Addresses();
        var titles = new Dictionary<string, string>(); // a page's own name, by the page
        var read = new List<(Line Line, string? Page)>();
        using var x = XmlReader.Create(xml, new XmlReaderSettings { IgnoreWhitespace = true, IgnoreComments = true });
        x.MoveToContent();
        x.Read();
        while (!x.EOF)
        {
            if (x.NodeType != XmlNodeType.Element)
            {
                x.Read();
                continue;
            }
            var e = (XElement)XNode.ReadFrom(x); // stands on the next one after it
            string Of(string name) => e.Descendants(name).FirstOrDefault()?.Value.Trim() ?? "";
            if (e.Attribute("IncludeWithFeature") is not null) continue; // part of a feature Windows may not have switched on
            if (!Holds(Of("Condition"), pc)) continue;
            string page = Of("PageID"), link = Of("DeepLink");
            if ((link.Length > 0 ? Opens(link, pc) : OpensPage(page, Of("PolicyIds"), addresses)) is not (var target, var args)) continue;
            if (pc.Say(Of("Description"))?.Trim().TrimEnd('.') is not { Length: > 0 } title) continue;
            bool whole = link.Length == 0 && Of("GroupID").Length == 0 && Of("SettingID").Length == 0;
            if (whole) titles.TryAdd(page, title);
            string words = Words(title, [pc.Say(Of("HighKeywords")), .. Of("Keywords").Split('@', StringSplitOptions.RemoveEmptyEntries).Select(k => pc.Say("@" + k)), .. Files(target, args)]);
            read.Add((new Line(IdStart + Of("Filename"), title, words, target, args, link.Length > 0 ? OnPanel : ""), whole || link.Length > 0 ? null : page));
        }
        // a page before what stands on it, and of one name the first
        return read.OrderBy(r => r.Page is not null).Select(r => r.Page is { } on ? r.Line with { On = titles.GetValueOrDefault(on) ?? OnUnnamed } : r.Line)
            .DistinctBy(l => l.Title).ToList();
    }

    private static (string Target, string Args)? OpensPage(string page, string addressesOfIt, Dictionary<string, string> known)
    {
        const string start = "SettingsPage";
        if (!page.StartsWith(start, StringComparison.Ordinal)) return null;
        string address = known.GetValueOrDefault(page[start.Length..]) ?? addressesOfIt.Split(';')[0];
        return address.Length > 0 ? ("ms-settings:" + address, "") : null;
    }

    /// What a link of the control panel's starts: a program of Windows, a page of the control panel, of Windows Security, or an
    /// address. Null: not on this PC.
    private static (string Target, string Args)? Opens(string link, Pc pc)
    {
        link = Environment.ExpandEnvironmentVariables(link);
        if (link.StartsWith("Microsoft.", StringComparison.Ordinal))
            return (Panel, "/name " + (link.Split('\\', 2) is [var item, var page] ? $"{item} /page {page}" : link));
        if (link.Contains(':') && !Path.IsPathRooted(link)) return (link, ""); // shell:::{…}, ms-…://
        int end = link.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (end < 0) return link == "None" ? null : ("windowsdefender://" + link.ToLowerInvariant(), "");
        string exe = link[..(end + 4)], args = link[(end + 4)..].Trim();
        if (!pc.HasFile(exe) || Files(exe, args).Any(f => !pc.HasFile(Path.Combine(System32, f)))) return null;
        // a console of Windows opens by its own file, whose icon it then has
        return exe.EndsWith(@"\mmc.exe", StringComparison.OrdinalIgnoreCase) ? (args, "") : (exe, args);
    }

    /// The names of the files a link starts, by which they are asked for too ("inetcpl.cpl", "certmgr.msc").
    private static IEnumerable<string> Files(string target, string args)
    {
        if (OwnWindow(target)) yield return Path.GetFileName(target);
        foreach (string part in args.Split(' ', ','))
            if (Path.GetExtension(part).ToLowerInvariant() is ".cpl" or ".msc") yield return Path.GetFileName(part);
    }

    /// A program that is itself what the line names, not one that shows a part of the control panel.
    private static bool OwnWindow(string target) => Path.IsPathRooted(target) && Path.GetFileName(target).ToLowerInvariant() is not ("control.exe" or "rundll32.exe" or "msdt.exe" or "xwizard.exe");

    /// Whether the line is meant for this PC. Conditions Bloom cannot ask for are taken as not met, as they name hardware or a
    /// domain, unless they are turned round ("not a server").
    private static bool Holds(string condition, Pc pc)
    {
        if (condition.Length == 0) return true;
        string[] parts = condition[(condition.IndexOf('#') + 1)..].Split(';');
        bool not = parts.Length > 1 && parts[1] == "1";
        string? Named(string name) => Array.IndexOf(parts, name) is > 0 and var i && i + 1 < parts.Length ? parts[i + 1] : null;
        bool met = parts[0] switch
        {
            "RegkeyExists" or "RegvalExists" => Named("Regkey") is { } key && pc.Value(key, Named("Regval")) is not null,
            "RegvalEquals" => Named("Regkey") is { } key && pc.Value(key, Named("Regval")) == Named("RegvalExpected"),
            _ => false,
        };
        return met != not;
    }

    private static readonly char[] Between = [' ', '\t', '\r', '\n', '\u00A0', ';', ',', '/', '(', ')', '"', '\'', '‘', '’', '“', '”', '?', '!'];

    internal static string Words(string title, IEnumerable<string?> more)
    {
        var seen = new HashSet<string>();
        var b = new StringBuilder();
        foreach (string? text in more.Prepend(title))
            foreach (string part in (text ?? "").ToLowerInvariant().Split(Between, StringSplitOptions.RemoveEmptyEntries))
                if (part.Trim('.', ':') is { Length: > 0 } word && seen.Add(word)) b.Append(' ').Append(word);
        if (Hangul.HasHangul(title)) b.Append(' ').Append(Hangul.Chosung(string.Concat(title.ToLowerInvariant().Where(char.IsLetterOrDigit))));
        return b.ToString();
    }

    /// Without what SystemItems has: the same page or tool, or one of the same name.
    private static IEnumerable<Line> NotByHand(IEnumerable<Line> all)
    {
        static string Opened(string target, string? args) => Path.GetFileName(target) + " " + args;
        var opened = SystemItems.All.Select(e => Opened(e.Target, e.Args)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var named = SystemItems.All.Select(e => e.Title).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return all.Where(l => !named.Contains(l.Title) && (l.On is not ("" or OnPanel) || !opened.Contains(Opened(l.Target, l.Args))));
    }

    // ── this PC ─────────────────────────────────────────────────────────────────────────────────
    private const string Security = "Microsoft.SecHealthUI_8wekyb3d8bbwe";
    private static readonly Lazy<string?> security = new(() => FullName(Security));

    /// A text of Windows' in its own language ("@shell32.dll,-24202", "@{windows?ms-resource://…}"). Null: it has none.
    private static string? Say(string given, char[] text)
    {
        if (given is not ['@', ..]) return given;
        // an app's texts are found by the app's full name, version and all
        if (given.Contains(Security, StringComparison.Ordinal)) given = given.Replace(Security, security.Value ?? Security, StringComparison.Ordinal);
        if (SHLoadIndirectString(given, text, text.Length, IntPtr.Zero) != 0) return null;
        int end = Array.IndexOf(text, '\0');
        return new string(text, 0, end < 0 ? text.Length : end);
    }

    private static string? Value(string key, string? name)
    {
        int cut = key.IndexOf('\\');
        var root = key[..Math.Max(cut, 0)] switch { "HKEY_LOCAL_MACHINE" => Registry.LocalMachine, "HKEY_CURRENT_USER" => Registry.CurrentUser, _ => null };
        using var k = root?.OpenSubKey(key[(cut + 1)..]);
        return k is null ? null : name is null ? "" : k.GetValue(name)?.ToString();
    }

    private static string? FullName(string family)
    {
        uint count = 0, length = 0;
        _ = GetPackagesByPackageFamily(family, ref count, null, ref length, null);
        if (count == 0) return null;
        var names = new IntPtr[count];
        var text = new char[length];
        return GetPackagesByPackageFamily(family, ref count, names, ref length, text) == 0 ? new string(text, 0, Array.IndexOf(text, '\0')) : null;
    }

    // ── kept ────────────────────────────────────────────────────────────────────────────────────
    // Windows gives each of its three thousand texts out singly, a second of processor time in all: what was read is kept until
    // Windows or its language changes.
    private const string Format = "1";
    private static string KeptFile => Paths.InLocal("windows-settings.txt");

    private static string Stamp(string file)
    {
        var info = new FileInfo(file);
        string? build = Value(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "UBR");
        return string.Join('|', Format, Environment.OSVersion.Version, build, GetUserDefaultUILanguage(), info.Name, info.Length, info.LastWriteTimeUtc.Ticks);
    }

    internal static List<Line>? Kept(string stamp)
    {
        // A cache that is locked or being replaced must not hide Windows' list until the next launch.
        try
        {
            return ReadKept(stamp);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static List<Line>? ReadKept(string stamp)
    {
        if (!File.Exists(KeptFile)) return null;
        var pages = new Dictionary<string, string>(); // the name of one page for all the lines on it
        var all = new List<Line>();
        bool first = true;
        foreach (string row in File.ReadLines(KeptFile))
        {
            if (first)
            {
                if (row != stamp) return null;
                first = false;
                continue;
            }
            if (row.Split('\t') is not [var id, var title, var words, var target, var args, var on]) return null;
            if (!pages.TryGetValue(on, out string? page)) pages[on] = page = on;
            all.Add(new Line(id, title, words, target, args, page));
        }
        return all.Count == 0 ? null : all;
    }

    private static void Keep(string stamp, List<Line> all)
    {
        var b = new StringBuilder(stamp).Append('\n');
        foreach (var l in all) b.AppendJoin('\t', l.Id, l.Title, l.Words, l.Target, l.Args, l.On).Append('\n');
        try
        {
            AtomicFile.WriteText(KeptFile, b.ToString(), durable: false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("windows settings cache", e); // rebuildable, not a failed save of the user's data
        }
    }

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] private static extern int SHLoadIndirectString(string source, [Out] char[] text, int size, IntPtr reserved);
    [DllImport("kernel32.dll")] private static extern ushort GetUserDefaultUILanguage();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern int GetPackagesByPackageFamily(string family, ref uint count, [Out] IntPtr[]? names, ref uint length, [Out] char[]? text);
}
