using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Bloom.Board.Host;

/// Where a participant stands with the host.
internal enum AdmissionState
{
    Pending,
    Approved,
    Rejected,
    Revoked,
}

/// What a PIN typed by a participant did.
internal enum PinResult
{
    Accepted,
    Wrong,
    LockedOut,
    NotRequired,
    Unknown,
}

/// One participant in the waiting room (immutable: each change replaces it). BlobTicket stays on the host and approved peer.
internal sealed record WaitingClient(string ClientId, string Nick, ShareRole Role, AdmissionState State, DateTimeOffset JoinedAt, bool PinPassed, int PinFailures, string BlobTicket);

/// The share's admission: everyone who opens a link waits here until the host approves them (RequireApproval, on by
/// default) and, when the share has a PIN, until they typed it (MaxPinAttempts wrong tries per client or
/// MaxTotalPinFailures across reconnects reject and lock PIN entry). Nothing of the board reaches a participant unless
/// CanReceiveData says so. Thread-safe; Changed and Left are raised outside the lock.
internal sealed class WaitingRoom
{
    public const int MaxPinAttempts = 5;
    public const int MaxTotalPinFailures = 20;
    public const int MaxClients = 64;
    public const int MaxPendingClients = 16;
    public const int MaxViewClients = 48;
    public const int MaxNickLength = 32;
    public static readonly TimeSpan PendingTimeout = TimeSpan.FromMinutes(5);

    private static readonly SemaphoreSlim PinGate = new(2, 2);

    private readonly object gate = new();
    private readonly Dictionary<string, WaitingClient> clients = new(StringComparer.Ordinal);
    private readonly byte[]? pinSalt;
    private readonly byte[]? pinHash;
    private int totalPinFailures;

    public WaitingRoom(bool requireApproval = true, string? pin = null)
    {
        RequireApproval = requireApproval;
        if (pin is null) return;
        if (!IsValidPin(pin)) throw new ArgumentException("A PIN is 4 to 6 digits.", nameof(pin));
        pinSalt = RandomNumberGenerator.GetBytes(16);
        pinHash = BoardCrypto.HashPin(pin, pinSalt);
    }

    /// The host approves each participant (otherwise a participant is in once the PIN, if any, is typed).
    public bool RequireApproval { get; }

    public bool HasPin => pinHash is not null;

    /// True once failed PIN attempts across the share reach MaxTotalPinFailures.
    public bool PinLockedOut
    {
        get
        {
            lock (gate) return totalPinFailures >= MaxTotalPinFailures;
        }
    }

    /// A participant arrived or changed state (approved, rejected, revoked, PIN typed).
    public event Action<WaitingClient>? Changed;

    /// A participant's connection ended.
    public event Action<WaitingClient>? Left;

    public static bool IsValidPin(string? pin) => pin is { Length: >= 4 and <= 6 } && pin.All(char.IsAsciiDigit);

    /// A new participant, waiting (or already in when neither approval nor a PIN is asked); null when the room or its
    /// pending/view capacity is full. Reserves MaxClients - MaxViewClients slots for edit participants.
    public WaitingClient? RegisterPending(string? nick, ShareRole role)
    {
        WaitingClient client;
        lock (gate)
        {
            if (clients.Count >= MaxClients) return null;
            int pendingCount = 0;
            int viewCount = 0;
            foreach (var existing in clients.Values)
            {
                if (existing.State == AdmissionState.Pending) pendingCount++;
                if (existing.Role == ShareRole.View) viewCount++;
            }
            if (pendingCount >= MaxPendingClients) return null;
            if (role == ShareRole.View && viewCount >= MaxViewClients) return null;
            bool open = !RequireApproval && !HasPin;
            client = new WaitingClient(BoardCrypto.NewToken(16), CleanNick(nick), role, open ? AdmissionState.Approved : AdmissionState.Pending,
                DateTimeOffset.UtcNow, !HasPin, 0, BoardCrypto.NewToken(32));
            clients[client.ClientId] = client;
        }
        Changed?.Invoke(client);
        return client;
    }

    /// Checks a PIN typed by a waiting participant; checks state & global lockout before running PBKDF2 under PinGate.
    public PinResult SubmitPin(string clientId, string? pin)
    {
        if (pinSalt is null || pinHash is null) return PinResult.NotRequired;
        lock (gate)
        {
            if (!clients.TryGetValue(clientId, out var pre)) return PinResult.Unknown;
            if (pre.PinPassed) return PinResult.Accepted;
            if (pre.State != AdmissionState.Pending || totalPinFailures >= MaxTotalPinFailures) return PinResult.LockedOut;
        }

        bool match = false;
        if (IsValidPin(pin))
        {
            PinGate.Wait();
            try
            {
                match = BoardCrypto.PinMatches(pin, pinSalt, pinHash);
            }
            finally
            {
                PinGate.Release();
            }
        }

        WaitingClient updated;
        PinResult result;
        lock (gate)
        {
            if (!clients.TryGetValue(clientId, out var client)) return PinResult.Unknown;
            if (client.PinPassed) return PinResult.Accepted;
            if (client.State != AdmissionState.Pending || totalPinFailures >= MaxTotalPinFailures) return PinResult.LockedOut;
            if (match)
            {
                updated = client with { PinPassed = true, State = RequireApproval ? AdmissionState.Pending : AdmissionState.Approved };
                result = PinResult.Accepted;
            }
            else
            {
                int failures = client.PinFailures + 1;
                totalPinFailures++;
                bool locked = failures >= MaxPinAttempts || totalPinFailures >= MaxTotalPinFailures;
                updated = client with { PinFailures = failures, State = locked ? AdmissionState.Rejected : AdmissionState.Pending };
                result = locked ? PinResult.LockedOut : PinResult.Wrong;
            }
            clients[clientId] = updated;
        }
        Changed?.Invoke(updated);
        return result;
    }

    /// Lets a waiting participant in (one who still owes the PIN is not); false when there is none waiting.
    public bool Approve(string clientId) =>
        Move(clientId, c => c.State == AdmissionState.Pending && c.PinPassed, AdmissionState.Approved);

    /// Turns a waiting participant away.
    public bool Reject(string clientId) => Move(clientId, c => c.State == AdmissionState.Pending, AdmissionState.Rejected);

    /// Rejects waiting participants whose pending age reached PendingTimeout.
    public int SweepExpiredPending(DateTimeOffset now)
    {
        var expired = new List<WaitingClient>();
        lock (gate)
        {
            foreach (var (id, client) in clients)
            {
                if (client.State == AdmissionState.Pending && now - client.JoinedAt >= PendingTimeout)
                {
                    var rejected = client with { State = AdmissionState.Rejected };
                    clients[id] = rejected;
                    expired.Add(rejected);
                }
            }
        }
        foreach (var c in expired) Changed?.Invoke(c);
        return expired.Count;
    }

    /// Takes a participant out, admitted or still waiting: from then on nothing more reaches them.
    public bool Revoke(string clientId) =>
        Move(clientId, c => c.State is AdmissionState.Approved or AdmissionState.Pending, AdmissionState.Revoked);

    /// Revokes everyone (the share stops).
    public void RevokeAll()
    {
        foreach (var c in ListClients()) Revoke(c.ClientId);
    }

    /// Forgets a participant whose connection ended.
    public void Leave(string clientId)
    {
        WaitingClient? gone;
        lock (gate)
            if (!clients.Remove(clientId, out gone)) return;
        Left?.Invoke(gone);
    }

    /// True only for an approved participant: the one check before any snapshot, op or blob byte goes out.
    public bool CanReceiveData(string? clientId)
    {
        if (clientId is null) return false;
        lock (gate)
            return clients.TryGetValue(clientId, out var c) && c.State == AdmissionState.Approved;
    }

    /// Verifies client admission, matching role, and secret BlobTicket in constant time.
    public bool VerifyBlobTicket(string? clientId, string? ticket, ShareRole role)
    {
        if (string.IsNullOrEmpty(clientId) || string.IsNullOrEmpty(ticket)) return false;
        WaitingClient? client;
        lock (gate)
            if (!clients.TryGetValue(clientId, out client) || client.State != AdmissionState.Approved) return false;
        return client.Role == role && BoardCrypto.TokenEquals(ticket, client.BlobTicket);
    }

    public WaitingClient? Get(string clientId)
    {
        lock (gate)
            return clients.TryGetValue(clientId, out var c) ? c : null;
    }

    /// Everyone here, in the order they arrived.
    public IReadOnlyList<WaitingClient> ListClients()
    {
        lock (gate)
            return clients.Values.OrderBy(c => c.JoinedAt).ToList();
    }

    private bool Move(string clientId, Func<WaitingClient, bool> allowed, AdmissionState to)
    {
        WaitingClient updated;
        lock (gate)
        {
            if (!clients.TryGetValue(clientId, out var client) || !allowed(client)) return false;
            updated = client with { State = to };
            clients[clientId] = updated;
        }
        Changed?.Invoke(updated);
        return true;
    }

    /// A nickname as others will see it: no control or format characters, single-spaced, at most MaxNickLength.
    private static string CleanNick(string? nick)
    {
        var sb = new StringBuilder();
        foreach (char c in (nick ?? "").Trim())
        {
            if (char.IsControl(c) || char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.Format) continue;
            if (char.IsWhiteSpace(c) && (sb.Length == 0 || sb[^1] == ' ')) continue;
            sb.Append(char.IsWhiteSpace(c) ? ' ' : c);
            if (sb.Length >= MaxNickLength) break;
        }
        string clean = sb.ToString().TrimEnd();
        if (clean.Length > 0 && char.IsHighSurrogate(clean[^1])) clean = clean[..^1];
        return clean.Length > 0 ? clean : "Guest";
    }
}
