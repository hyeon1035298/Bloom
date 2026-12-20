using System;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Bloom.Ai;

/// One model a Claude account offers, as its Claude Code lists it (ClaudeModelQuery). `Value` is what --model takes
/// ("default" is the account's recommended model and follows its newest one), `Resolved` the model it runs
/// ("claude-opus-5-5"), `DisplayName` and `Description` the CLI's own words ("Opus", "Opus 5.5 · Best for …"), `Levels`
/// its --effort levels (none: it takes no level) and `ThinkingOff` whether thinking can be turned off (the legacy "fast" effort).
/// SupportsFast is a separate capability. A saved list predating it must not opt in.
internal sealed partial record ClaudeModel(string Value, string Resolved, string DisplayName, string Description, string[] Levels, bool ThinkingOff, bool SupportsFast = false)
{
    /// The value of the account's recommended model.
    public const string Default = "default";

    /// "Opus 5.5" at the head of a description: the family, then its version.
    [GeneratedRegex(@"^(?<family>[A-Za-z][A-Za-z ]*?)\s+(?<version>\d+(?:\.\d+)*)\b")]
    private static partial Regex Versioned();

    /// What separates the head of a description from the rest ("Opus 5.5 · Best for …").
    private const char Separator = '·';

    /// How Claude model ids start ("claude-opus-5-5").
    public const string Prefix = "claude-";

    [JsonIgnore]
    public bool IsDefault => Value == Default;

    /// The alias of the family it runs: "opus" of "claude-opus-5-5", "fable" of "claude-fable-5-2"; "" for an id of
    /// another shape.
    [JsonIgnore]
    public string Family => Resolved.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)
        ? Resolved[Prefix.Length..].Split('-')[0].ToLowerInvariant() : "";

    /// As people read it: the display name with the version the description starts with ("Opus" + "Opus 5.5 · …" →
    /// "Opus 5.5", "Opus (1M context)" → "Opus 5.5 (1M context)"); the recommended one by the model it runs ("Default
    /// (recommended)" → "Opus 5.5"). Without a version: the display name, else the model id read as a name.
    [JsonIgnore]
    public string Name
    {
        get
        {
            var head = Versioned().Match(Description.Split(Separator)[0].Trim());
            bool named = !IsDefault && DisplayName.Length > 0;
            if (head.Success)
            {
                string family = head.Groups["family"].Value.Trim(), version = head.Groups["version"].Value;
                if (!named) return family + " " + version;
                return DisplayName.StartsWith(family, StringComparison.OrdinalIgnoreCase)
                    ? DisplayName[..family.Length] + " " + version + DisplayName[family.Length..]
                    : DisplayName + " " + version;
            }
            if (named) return DisplayName;
            return Resolved.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) ? AiModels.T3Name(Resolved) : Value;
        }
    }
}
