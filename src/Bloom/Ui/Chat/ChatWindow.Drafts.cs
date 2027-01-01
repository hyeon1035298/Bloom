using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Bloom.Ai;
using Bloom.Search;

namespace Bloom.Ui;

/// Unsent words and original file paths stay in this window, never in a second history on disk.
internal sealed partial class ChatWindow
{
    private sealed record InputDraft(string Text, string[] Files, int Start, int Length, string? Question);

    private readonly Dictionary<ChatThread, InputDraft> drafts = new();
    private int composerVersion;
    private string? typedFor; // null: blank, empty: ordinary message, else the question being answered

    private void SwitchInput(ChatThread was, bool removed)
    {
        composerVersion++;
        // The original shared Bloom composer stays as it was between local chats. Never carry it across T3.
        if (was.T3 is null && !AiModels.IsT3(was.Model) && thread.T3 is null && !AiModels.IsT3(thread.Model) && !drafts.ContainsKey(thread)) return;
        if (!removed && (input.Text.Length > 0 || files.Count > 0))
            drafts[was] = new(input.Text, files.ToArray(), input.SelectionStart, input.SelectionLength, typedFor);
        bool undo = input.IsUndoEnabled;
        input.IsUndoEnabled = false; // Ctrl+Z in the next project must not restore the previous project's words
        try
        {
            files.Clear();
            if (drafts.Remove(thread, out var d))
            {
                input.Text = d.Text;
                input.Select(d.Start, d.Length);
                typedFor = d.Question;
                if (thread.T3 is not { ViewOnly: true }) files.AddRange(d.Files);
            }
            else
            {
                input.Clear();
                typedFor = null;
            }
        }
        finally { input.IsUndoEnabled = undo; }
    }

    // An upload may finish after a switch. Put the rejected paths back only with the original composer.
    private void KeepRejected(ChatThread t, string text, IReadOnlyList<(string Path, string Why)> rejected)
    {
        if (rejected.Count == 0) return;
        drafts.TryGetValue(t, out var d);
        var paths = (d?.Files ?? []).Concat(rejected.Select(x => x.Path)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        drafts[t] = d is { Text.Length: > 0 } ? d with { Files = paths } : new(text, paths, text.Length, 0, null);
        BuildList();
    }

    // A draft with no first message has no history row to come back to.
    private void DraftRows()
    {
        foreach (var (t, d) in drafts)
        {
            if (t.T3?.ThreadId is not null || host.Chats.Threads.Contains(t)) continue;
            string name = FolderMenu.NameOf(T3, t);
            if (name.Length == 0) name = NameOf(t);
            string words = d.Text.Trim(), first = words.Split('\n')[0].Trim();
            var row = new SideRow(Theme.Glyph(NewGlyph, PinSize, Theme.P.TextDim), SideRow.Title(first.Length > 0 ? first : name), SideRow.End(Tr("작성 중", "Writing")))
            {
                ToolTip = name + (words.Length > 0 ? "\n" + words[..Math.Min(words.Length, DraftTip)] : ""),
            };
            row.TakeKeyboard(() => Open(t), t);
            row.MouseLeftButtonUp += (_, e) =>
            {
                Open(t);
                e.Handled = true;
            };
            list.Children.Add(row);
        }
    }

    /// How much of a draft its tooltip shows.
    private const int DraftTip = 80;
}
