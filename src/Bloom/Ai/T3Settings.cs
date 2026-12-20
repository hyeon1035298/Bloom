using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Bloom.Core;

namespace Bloom.Ai;

/// T3 Code's settings (~\.t3\userdata\settings.json), read only and only for its provider instances (T3Instance): the
/// driver of the instance a T3 thread runs on (T3Threads), and the Claude Code and Codex homes T3 counts usage of, which
/// the token count counts too (UsageHomes). Read again only when the file changed (the composer asks on every key).
/// T3's `secrets` folder is never read.
internal static class T3Settings
{
    /// T3's own data folder.
    // The runtime, CLI and read-only thread checks must refer to the same T3 installation, including in isolated tests.
    internal static Func<string> HomeOf = () => Path.Combine(Paths.Home, ".t3");
    public static string UserData => Path.Combine(HomeOf(), "userdata");

    private static string SettingsFile => Path.Combine(UserData, "settings.json");

    /// T3's value of `usageAccess` for an instance whose usage it may count.
    private const string Allowed = "allowed";

    private static readonly object gate = new();
    private static (long Stamp, Dictionary<string, T3Instance> All)? read; // (gate)

    /// The instances by id as the file is now; none when it is not there or can't be read.
    public static IReadOnlyDictionary<string, T3Instance> Instances()
    {
        try
        {
            var info = new FileInfo(SettingsFile);
            long stamp = info.Exists ? info.LastWriteTimeUtc.Ticks ^ info.Length : 0;
            lock (gate)
            {
                if (read is not { } known || known.Stamp != stamp)
                {
                    known = (stamp, stamp == 0 ? new() : Parse(File.ReadAllText(SettingsFile)));
                    read = known;
                }
                return known.All;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new Dictionary<string, T3Instance>();
        }
    }

    /// The settings' text → each provider instance with a driver; none for a broken file (T3 writing it, another shape).
    internal static Dictionary<string, T3Instance> Parse(string settings)
    {
        var all = new Dictionary<string, T3Instance>(StringComparer.Ordinal);
        try
        {
            using var doc = JsonDocument.Parse(settings);
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("providerInstances", out var instances) || instances.ValueKind != JsonValueKind.Object) return all;
            foreach (var i in instances.EnumerateObject())
            {
                var v = i.Value;
                if (v.ValueKind != JsonValueKind.Object || Text(v, "driver") is not { Length: > 0 } driver) continue;
                var environment = new Dictionary<string, string>(StringComparer.Ordinal);
                if (v.TryGetProperty("environment", out var env) && env.ValueKind == JsonValueKind.Array)
                    foreach (var e in env.EnumerateArray())
                        if (e.ValueKind == JsonValueKind.Object && Text(e, "name") is { Length: > 0 } name && Text(e, "value") is { } value) environment[name] = value;
                string? home = v.TryGetProperty("config", out var config) && config.ValueKind == JsonValueKind.Object ? Text(config, "homePath") : null;
                bool enabled = !(v.TryGetProperty("enabled", out var on) && on.ValueKind == JsonValueKind.False);
                all[i.Name] = new T3Instance(i.Name, driver, enabled, Text(v, "usageAccess"), home, environment);
            }
        }
        catch (JsonException)
        {
            all.Clear();
        }
        return all;
    }

    private static string? Text(JsonElement e, string name) => e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;

    /// The (Kind "claude" or "chatgpt", home) of each Claude Code and Codex instance T3 counts usage of; none while 설정 >
    /// AI 'T3 Code 연결' is off (`linked`), where Bloom asks T3 nothing.
    public static List<(string Kind, string Home)> UsageHomes(bool linked) => linked ? UsageHomes(Instances().Values, CodexEndpoint.Local) : [];

    /// As T3 picks them: driver claudeAgent or codex, on, usageAccess "allowed"; the home is config.homePath, else the
    /// instance's CLAUDE_CONFIG_DIR / CODEX_HOME, else the CLI's default (ClaudeWatch.Home, CodexAuth.DefaultHome). A
    /// Codex home `local` says runs a model on this PC is left out.
    internal static List<(string Kind, string Home)> UsageHomes(IEnumerable<T3Instance> instances, Func<string, bool> local)
    {
        var homes = new List<(string, string)>();
        foreach (var i in instances)
        {
            string? kind = i.Driver switch { "claudeAgent" => "claude", "codex" => "chatgpt", _ => null };
            if (kind is null || !i.Enabled || i.UsageAccess != Allowed) continue;
            bool claude = kind == "claude";
            string home = Expand(i.HomePath) ?? Expand(i.Environment.GetValueOrDefault(claude ? "CLAUDE_CONFIG_DIR" : "CODEX_HOME"))
                ?? (claude ? ClaudeWatch.Home : CodexAuth.DefaultHome());
            if (!claude && local(home)) continue;
            homes.Add((kind, home));
        }
        return homes;
    }

    /// A configured folder as T3 takes it: trimmed, "~" for the user's folder; null when empty.
    private static string? Expand(string? path)
    {
        string p = path?.Trim() ?? "";
        if (p.Length == 0) return null;
        if (p == "~") return Paths.Home;
        return p.StartsWith("~/", StringComparison.Ordinal) || p.StartsWith("~\\", StringComparison.Ordinal) ? Path.Combine(Paths.Home, p[2..]) : p;
    }
}
