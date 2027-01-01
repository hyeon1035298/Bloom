using System;

namespace Bloom.Ai;

/// A plan check can give numbers, require a sign-in, or say nothing about either (default). Only the second
/// disables the account in the chat picker. These are the CLI's own diagnostics, not a model's answer.
internal readonly record struct UsageLookup(UsageAccount? Card, bool SignedOut = false)
{
    public static UsageLookup NeedsLogin => new(null, true);

    public static UsageLookup Failed(string message)
    {
        bool Has(string text) => message.Contains(text, StringComparison.OrdinalIgnoreCase);
        return Has("not logged in") || Has("not signed in") || Has("not authenticated") || Has("unauthorized")
            || Has("authentication required") || Has("authentication_error") || Has("login required") || Has("requires login")
            || Has("please log in") || Has("please sign in") || Has("run /login") || Has("run agy login") || Has("run codex login")
            || Has("HTTP 401") || Has("status 401") ? NeedsLogin : default;
    }
}
