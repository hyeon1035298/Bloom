using System;
using System.Diagnostics;
using System.Linq;
using System.Text;

namespace Bloom.Ai;

internal static class Cli
{
    /// A CLI with its three streams redirected, all UTF-8 without a byte-order mark, no window of its own, run in `cwd`.
    public static ProcessStartInfo RedirectedPsi(string exe, string cwd)
    {
        var utf8 = new UTF8Encoding(false);
        return new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = utf8,
            StandardErrorEncoding = utf8,
            StandardInputEncoding = utf8,
            WorkingDirectory = cwd,
        };
    }

    /// Codex's own shell tool stays off in Bloom's chats and one-shot asks: its read-only sandbox still reads the whole
    /// disk and approvals are off (the chat can't answer them), so a model a page talked into it could read anything.
    /// Bloom's chats act on the PC only through Bloom's MCP tool, which asks in the chat.
    public static readonly string[] CodexNoShell = { "--disable", "shell_tool" };

    /// The `env` of a Codex MCP server entry that starts one of Bloom's relays (`-c mcp_servers.<name>.env=…`): this
    /// run's key (Core.McpKey).
    public static string CodexRelayEnv => "{ " + Core.McpKey.Variable + " = \"" + Core.McpKey.Value + "\" }";

    /// The CLIs run on their own logins only (Claude OAuth, Codex's ChatGPT login): no API keys and
    /// no routing from a Claude / Codex session that may have started us. Their config folders stay.
    public static void CleanEnvironment(ProcessStartInfo psi)
    {
        foreach (string k in psi.Environment.Keys.ToList())
            if ((k.StartsWith("CLAUDE", StringComparison.OrdinalIgnoreCase) && !k.Equals("CLAUDE_CONFIG_DIR", StringComparison.OrdinalIgnoreCase))
                || k.StartsWith("ANTHROPIC", StringComparison.OrdinalIgnoreCase)
                || k.StartsWith("OPENAI_", StringComparison.OrdinalIgnoreCase)
                || (k.StartsWith("CODEX_", StringComparison.OrdinalIgnoreCase) && !k.Equals("CODEX_HOME", StringComparison.OrdinalIgnoreCase)))
                psi.Environment.Remove(k);
    }
}
