using System.Collections.Generic;
using System.Text;

namespace Bloom.Lab;

/// The messages a Extract Taste run sends the AI (the instructions are Assets\Lab\taste.md): the first one with what was
/// measured and the template, the gate's report for a fix round, the user's words for a change. Every call is a fresh one,
/// so each carries the file it works on.
internal static class TasteRequest
{
    /// A digest longer than this is cut: the page's most used values come first in it.
    public const int DigestMax = 24000;

    /// The first message. `label` names the source (an address, a file name), `notes` describes each attached picture in
    /// the order they are attached, `digest` is the measured text of a site (empty for a picture or a video).
    public static string First(TasteSource source, string label, IReadOnlyList<string> notes, string digest, string template)
    {
        var sb = new StringBuilder();
        sb.Append("Source: ").Append(source switch
        {
            TasteSource.Url => "a website, ",
            TasteSource.Picture => "a picture, ",
            _ => "a video, ",
        }).AppendLine(label);
        sb.AppendLine();
        if (notes.Count > 0)
        {
            sb.AppendLine("Pictures attached, in this order:");
            for (int i = 0; i < notes.Count; i++) sb.Append(i + 1).Append(". ").AppendLine(notes[i]);
            sb.AppendLine();
        }
        if (digest.Length > 0)
        {
            sb.AppendLine("Measured digest of what the page renders (computed styles, most used first):");
            sb.AppendLine("<digest>");
            sb.AppendLine(Cut(digest));
            sb.AppendLine("</digest>");
            sb.AppendLine();
        }
        else
        {
            sb.AppendLine("Nothing was measured by a tool: read sizes, colours and spacing off the pictures and mark them with ≈ in the header.");
            sb.AppendLine();
        }
        sb.AppendLine("Template to start from (keep its structure, replace every example and every placeholder):");
        sb.AppendLine("<template-file>");
        sb.AppendLine(template);
        sb.AppendLine("</template-file>");
        sb.AppendLine();
        sb.Append("Write the whole index.html and the summary JSON.");
        return Unix(sb);
    }

    /// A fix round: what the gate found in `html`.
    public static string Fix(IReadOnlyList<string> problems, IReadOnlyList<string> warnings, string html)
    {
        var sb = new StringBuilder();
        sb.AppendLine("The check found these problems in your index.html. Fix every one of them:");
        foreach (string p in problems) sb.Append("- ").AppendLine(p);
        if (warnings.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("Warnings (fix them where it is cheap):");
            foreach (string w in warnings) sb.Append("- ").AppendLine(w);
        }
        sb.AppendLine();
        sb.AppendLine("The source's pictures are not attached again; keep every value that is not part of a problem.");
        sb.AppendLine("<current-file>");
        sb.AppendLine(html);
        sb.AppendLine("</current-file>");
        return Unix(sb);
    }

    /// A change the user asks for in the composer.
    public static string Change(string request, string html)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Change the canvas as the user asks. Keep every piece and value they do not mention.");
        sb.AppendLine("<request>");
        sb.AppendLine(request.Trim());
        sb.AppendLine("</request>");
        sb.AppendLine("Pictures the user attached, if any, come with this message.");
        sb.AppendLine("<current-file>");
        sb.AppendLine(html);
        sb.AppendLine("</current-file>");
        return Unix(sb);
    }

    /// The message with plain line feeds, whatever the platform's AppendLine writes.
    private static string Unix(StringBuilder sb) => sb.ToString().Replace("\r\n", "\n");

    private static string Cut(string digest) =>
        digest.Length <= DigestMax ? digest : digest[..DigestMax] + "\n… (cut)";
}
