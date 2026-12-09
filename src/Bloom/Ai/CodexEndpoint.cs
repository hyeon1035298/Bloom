using System;
using System.Collections.Generic;
using System.IO;

namespace Bloom.Ai;

/// Whether a Codex home talks to a model on this PC: its config.toml's `model_provider` names a
/// `[model_providers.<id>]` whose `base_url` is a loopback address (localhost, 127.x, ::1). Such a home's tokens are no
/// API spend, so the token count leaves it out, as the usage of other PCs leaves out local endpoints. Only those two
/// keys are read, with as little TOML as they need (a top-level `key = "value"`, a table header).
internal static class CodexEndpoint
{
    /// The home's config.toml points at a loopback endpoint; false when it can't be read.
    public static bool Local(string home)
    {
        string file = Path.Combine(home, "config.toml");
        try
        {
            return File.Exists(file) && LocalConfig(File.ReadAllText(file));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// The config's text points at a loopback endpoint.
    internal static bool LocalConfig(string toml)
    {
        string? provider = null, table = null;
        // the providers' urls, met before or after model_provider: the matching one is looked up at the end
        var urls = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string raw in toml.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            if (line[0] == '[')
            {
                table = line.StartsWith("[[", StringComparison.Ordinal) ? "" : Unquote(line.Trim('[', ']').Trim());
                continue;
            }
            if (Pair(line) is not var (key, value)) continue;
            if (table is null && key == "model_provider") provider = value;
            else if (key == "base_url" && table is not null && table.StartsWith(ProvidersTable, StringComparison.Ordinal)) urls[Unquote(table[ProvidersTable.Length..])] = value;
        }
        return provider is not null && urls.TryGetValue(provider, out string? url) && Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.IsLoopback;
    }

    private const string ProvidersTable = "model_providers.";

    /// `key = "value"` (or 'value') → its key and value; null for any other line.
    private static (string Key, string Value)? Pair(string line)
    {
        int eq = line.IndexOf('=', StringComparison.Ordinal);
        if (eq <= 0) return null;
        string key = Unquote(line[..eq].Trim()), value = line[(eq + 1)..].Trim();
        if (value.Length < 2 || (value[0] != '"' && value[0] != '\'')) return null;
        int end = value.IndexOf(value[0], 1);
        return end < 0 ? null : (key, value[1..end]);
    }

    private static string Unquote(string s) => s.Length >= 2 && (s[0] == '"' || s[0] == '\'') && s[^1] == s[0] ? s[1..^1] : s;
}
