using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Bloom.App;

namespace Bloom.Ai;

/// T3Chats: files sent to a T3 thread with the words typed. Each goes up to T3 on its own (t3_attachment_prepare_upload
/// gives a signed path on T3's address, the bytes are posted there), then one message carries them all
/// (t3_thread_send_attachments; a new chat's launch carries them instead). What T3 won't take is not sent and comes back
/// with why, for the chips.
internal sealed partial class T3Chats
{
    /// At most this many files go with one message; a picture at most ImageBytes (T3 hands it to the model as an image),
    /// any file at most FileBytes (t3_attachment_prepare_upload's and t3_thread_send_attachments' limits).
    internal const int MaxAttachments = 8;
    internal const long ImageBytes = 10L * 1024 * 1024, FileBytes = 50L * 1024 * 1024;

    /// A file T3 takes: where it is, the name T3 shows, image or file (T3's two kinds), its media type, its size.
    internal sealed record Attachment(string Path, string Name, string Type, string Mime, long Size);

    /// How SendFiles went: the send (as Send's: How steered, queued, started; else why not), and the files not sent with
    /// why (RejectNote words it): too-many, too-big, empty, unreadable, t3-off, failed.
    public sealed record FilesSent(T3Agent.Sent Sent, List<(string Path, string Why)> Rejected);

    // t3_pending_request only takes answers. A file would go to t3_thread_send_attachments as a separate turn.
    internal static string AnswerFirst => Tr("질문에 먼저 답한 뒤 파일을 보내세요", "Answer the question before sending files");
    internal static string QuestionChanged => Tr("질문이 바뀌었습니다. 내용을 확인한 뒤 다시 보내세요", "The question changed. Check your reply and send it again");

    internal static string? QuestionId(ChatThread t) => t.T3 is not null ? t.Messages.LastOrDefault()?.Question?.RequestId
        : AiModels.IsT3(t.Model) ? t.T3WaitingFor : null;

    // Stop once for review if a different question arrived, or the user answered elsewhere while typing.
    internal static bool ReplyChanged(ChatThread t, ref string? typedFor)
    {
        var now = QuestionId(t) ?? "";
        if (typedFor is null || typedFor == now) return false;
        typedFor = now;
        return true;
    }

    /// `text` with the files at `paths` into the chat: an open thread takes them as one message (into its running turn
    /// or the next, as Send), a new chat is made in T3 with them. The words and the files show at once and the answer is
    /// followed, as Send's. Nothing goes when no file is left to send (no-files), nor to an Antigravity thread.
    public Task<FilesSent> SendFiles(ChatThread t, string text, IReadOnlyList<string> paths) => OnItsWay(t, Deliver(t, text, paths));

    private readonly List<(ChatThread Chat, Task Send)> going = new();

    /// A message on its way to T3 while its files go up or its thread is made. It goes on what the chat stood on when it
    /// was sent, so a model picked meanwhile waits for it (Configure).
    private async Task<T> OnItsWay<T>(ChatThread t, Task<T> send)
    {
        going.Add((t, send));
        try { return await send; }
        finally { going.Remove((t, send)); }
    }

    private async Task<FilesSent> Deliver(ChatThread t, string text, IReadOnlyList<string> paths)
    {
        if (shutdown || t.T3 is not { } r) return new(new(false, "failed"), new());
        if (Barred(t)) return new(new(false, T3Agent.ViewOnly), new());
        FilesSent Waiting() => new(new(false, "no-files"), paths.Select(path => (path, "question")).ToList());
        if (QuestionId(t) is not null) return Waiting();
        var (taken, rejected) = Sort(paths.Select(p => (p, SizeOf(p))).ToList());
        if (taken.Count == 0) return new(new(false, "no-files"), rejected);
        var files = taken.Select(a => a.Path).ToList(); // shown on the message; a file that doesn't go up leaves it
        string? id = r.ThreadId;
        bool wasActive = r.Active;
        Echo? echo = null;
        if (id is not null)
        {
            failed.Remove(id);
            echo = Add(id, text, files);
            Render(t, null, t.Messages.LastOrDefault()?.ApprovalWait == true);
        }
        else
        {
            if (t.Messages.Any(m => m.Streaming)) return new(new(false, "busy"), rejected); // its launch is still out
            t.Messages.Clear();
            t.Messages.Add(new ChatMessage { Role = "user", Text = text, Files = files });
            t.Messages.Add(new ChatMessage { Role = "assistant", Streaming = true, Status = Tr("보내는 중…", "Sending…") });
            updated(t);
        }

        var attachments = new JsonArray();
        string lastWhy = "failed";
        foreach (var a in taken)
        {
            var (upload, why) = await Upload(a);
            if (shutdown) return new(new(false, "failed"), rejected);
            if (upload is not null) attachments.Add(AttachmentRef(a, upload));
            else
            {
                rejected.Add((a.Path, why));
                files.Remove(a.Path);
                lastWhy = why;
            }
        }

        if (id is null)
        {
            t.Messages.Clear(); // Launch shows the message again, with only what went up
            if (attachments.Count == 0)
            {
                t.Messages.Add(new ChatMessage { Role = "user", Text = text });
                t.Messages.Add(new ChatMessage { Role = "assistant", Error = true, Text = Notices.SentNote(new T3Agent.Sent(false, lastWhy)) });
                updated(t);
                return new(new(false, lastWhy), rejected);
            }
            var (made, launchWhy) = await Launch(t, text, null, attachments, files);
            return new(made is not null ? new(true, "started") : new(false, launchWhy), rejected);
        }

        // An upload can outlast a follow poll. A file must not start a separate turn past a new question.
        var pending = t.Messages.LastOrDefault()?.Question;
        if (pending is null && attachments.Count > 0) pending = await ReadQuestion(Link, id, life.Token);
        if (shutdown)
        {
            Discard(attachments);
            return new(new(false, "failed"), rejected);
        }
        if ((t.Messages.LastOrDefault()?.Question ?? pending) is { } question)
        {
            Discard(attachments);
            Withdraw(id, echo);
            Render(t, question, false);
            return Waiting();
        }
        var sent = attachments.Count == 0 ? new T3Agent.Sent(false, lastWhy) : await SendUploads(id, text, attachments, wasActive);
        if (shutdown) return new(sent, rejected);
        var current = t.Messages.LastOrDefault();
        if (!sent.Ok)
        {
            Discard(attachments);
            Withdraw(id, echo);
            failed[id] = (text, files, Notices.SentNote(sent));
            Render(t, current?.Question, current?.ApprovalWait == true);
            return new(sent, rejected);
        }
        if (sent.How is "steered" or "queued") Noted?.Invoke(t, Notices.SentNote(sent));
        if (current?.Question is not null || current?.ApprovalWait == true) return new(sent, rejected);
        t.T3!.Status = "running"; // until the next read says otherwise
        t.T3.Pending = 0;
        Render(t, null, false);
        failures = 0;
        if (ReferenceEquals(t, followed)) _ = Tick();
        _ = Refresh();
        return new(sent, rejected);
    }

    /// The uploads as one message to the thread: steered into the running turn (the thread was working), started (it
    /// wasn't), or queued (T3 put it in a turn after this one).
    private async Task<T3Agent.Sent> SendUploads(string id, string text, JsonArray attachments, bool wasActive)
    {
        var got = await Link.Act("t3_thread_send_attachments", SendAttachmentsArgs(id, attachments, text), life.Token);
        if (got.Node is not { } node) return new(false, got.Why);
        return new(true, T3Wire.RunStatus(node) == "queued" ? "queued" : wasActive ? "steered" : "started");
    }

    private Task<(string? Id, string Why)> Upload(Attachment a) => UploadVia(Link, a, life.Token);

    private void Discard(JsonArray attachments) => DiscardVia(Link, attachments);

    /// One file up to T3 through `link`: its upload's id, or why not (Upload's, or T3's answer's). Also T3Session's.
    internal static async Task<(string? Id, string Why)> UploadVia(IT3Link link, Attachment a, CancellationToken ct, bool requireChat = false)
    {
        var got = await link.Act("t3_attachment_prepare_upload", PrepareArgs(a), ct);
        if (got.Node is not { } node) return (null, got.Why);
        if (T3Wire.Ticket(node) is not { } ticket) return (null, "failed");
        string why = requireChat && !T3Session.On ? "t3-off" : await link.Upload(ticket.Path, a.Path, a.Size, ct);
        if (why.Length == 0) return (ticket.Id, "");
        DiscardVia(link, new JsonArray(new JsonObject { ["id"] = ticket.Id }));
        return (null, why);
    }

    /// Uploads no message took, let go in T3 (else T3 sweeps them a day later); nothing waits on it.
    internal static void DiscardVia(IT3Link link, JsonArray attachments)
    {
        foreach (var a in attachments)
            if (a?["id"]?.GetValue<string>() is { } id) _ = link.Act("t3_attachment_discard", new JsonObject { ["attachmentId"] = id }, CancellationToken.None);
    }

    /// The files T3 takes, in order, and those it doesn't with why: unreadable (no file there: a size below 0), empty,
    /// too-big (over FileBytes), too-many (past MaxAttachments of those taken).
    /// The files of `paths` T3 won't take, with why (as SendFiles would say before sending): for the chips under the line.
    internal static List<(string Path, string Why)> Rejects(IReadOnlyList<string> paths) => Sort(paths.Select(p => (p, SizeOf(p))).ToList()).Rejected;

    internal static (List<Attachment> Taken, List<(string Path, string Why)> Rejected) Sort(IReadOnlyList<(string Path, long Size)> files)
    {
        var taken = new List<Attachment>();
        var rejected = new List<(string Path, string Why)>();
        foreach (var (path, size) in files)
        {
            string? why = size < 0 ? "unreadable" : size == 0 ? "empty" : size > FileBytes ? "too-big" : taken.Count >= MaxAttachments ? "too-many" : null;
            if (why is not null) rejected.Add((path, why));
            else taken.Add(Describe(path, size));
        }
        return (taken, rejected);
    }

    /// A file as T3 takes it: a picture of a kind T3 shows the model as an image, up to ImageBytes; anything else (a
    /// bigger picture too) as a file.
    internal static Attachment Describe(string path, long size)
    {
        string name = Path.GetFileName(path);
        return Chats.ImageType(path) is { } image && size <= ImageBytes ? new(path, name, "image", image, size) : new(path, name, "file", Chats.ImageType(path) ?? FileType(path), size);
    }

    /// A file's media type by its extension, for T3's name of it; any other is plain bytes.
    internal static string FileType(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".txt" or ".log" => "text/plain",
        ".md" => "text/markdown",
        ".csv" => "text/csv",
        ".html" or ".htm" => "text/html",
        ".json" => "application/json",
        ".xml" => "application/xml",
        ".pdf" => "application/pdf",
        ".svg" => "image/svg+xml",
        ".zip" => "application/zip",
        _ => "application/octet-stream",
    };

    internal static long SizeOf(string path)
    {
        try
        {
            var file = new FileInfo(path);
            return file.Exists ? file.Length : -1;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return -1;
        }
    }

    internal static JsonObject PrepareArgs(Attachment a) =>
        new() { ["upload"] = new JsonObject { ["type"] = a.Type, ["name"] = a.Name, ["mimeType"] = a.Mime, ["sizeBytes"] = a.Size } };

    internal static JsonObject AttachmentRef(Attachment a, string uploadId) =>
        new() { ["type"] = a.Type, ["id"] = uploadId, ["name"] = a.Name, ["mimeType"] = a.Mime, ["sizeBytes"] = a.Size };

    /// t3_thread_send_attachments' arguments: the uploads (AttachmentRef's) and the words with them (none sent when empty).
    internal static JsonObject SendAttachmentsArgs(string threadId, JsonArray attachments, string text)
    {
        var args = new JsonObject { ["threadId"] = threadId, ["attachments"] = attachments.DeepClone() };
        if (text.Trim().Length > 0) args["message"] = text;
        return args;
    }

    /// Why a file wasn't sent (SendFiles' Rejected), as its chip says it.
    public static string RejectNote(string why) => why switch
    {
        "question" => AnswerFirst,
        "too-many" => Tr($"한 번에 {MaxAttachments}개까지 보낼 수 있습니다", $"Up to {MaxAttachments} files at once"),
        "too-big" => Tr("50MB가 넘는 파일은 보낼 수 없습니다", "Files over 50 MB can't be sent"),
        "empty" => Tr("빈 파일은 보낼 수 없습니다", "Empty files can't be sent"),
        "unreadable" => Tr("파일을 읽을 수 없습니다", "Could not read the file"),
        "t3-off" => Notices.SentNote(new T3Agent.Sent(false, why)),
        _ => Tr("T3에 올리지 못했습니다", "Could not upload to T3"),
    };
}
