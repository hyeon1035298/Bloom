namespace Bloom.Ai;

/// The kind of log a token-count root holds (TokenScan.Roots): Claude Code's projects folder, Codex's sessions and
/// archived_sessions folders, or an Antigravity conversations folder (AntigravityLog).
internal enum TokenSource : byte { Claude, Codex, Antigravity }
