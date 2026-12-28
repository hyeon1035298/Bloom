using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Bloom.Ai;

namespace Bloom.Ui;

/// What the AI chat window's rail "이 대화의 질문" lists and marks: the user's messages of the open conversation, one line
/// each, and the one being read. The rail shows from Least entries on (one question has nowhere to jump to).
internal static partial class QuestionRail
{
    public const int Least = 2;

    /// How far down the view the reading line sits: the entry whose message starts above it is the one being read.
    public const double ReadingLine = 0.3;

    /// The user's messages as the rail lists them: where each is in the conversation and its line.
    public static List<(int At, string Line)> Entries(IReadOnlyList<ChatMessage> messages)
    {
        var list = new List<(int, string)>();
        for (int i = 0; i < messages.Count; i++)
        {
            var m = messages[i];
            if (m.Role != "user") continue;
            list.Add((i, Line(m)));
        }
        return list;
    }

    /// A message in one line: its first one, its spaces folded (a message of files alone: the first file's name; a Bloom
    /// Lens picture alone: 화면).
    public static string Line(ChatMessage m)
    {
        foreach (string line in m.Text.Split('\n'))
        {
            string folded = Spaces().Replace(line, " ").Trim();
            if (folded.Length > 0) return folded;
        }
        if (m.Files is { Count: > 0 } files) return Path.GetFileName(files[0]);
        return m.Image is not null ? Tr("화면", "Screen") : "";
    }

    /// The entry being read → its index in `tops` (each entry's message top in the scrolled content, in order), -1 when
    /// there is none. The last one starting above the reading line; with the view scrolled to its end, the last one
    /// starting inside it (the last question may never reach the reading line).
    public static int Current(IReadOnlyList<double> tops, double offset, double viewport, double extent)
    {
        if (tops.Count == 0) return -1;
        bool atEnd = offset + viewport >= extent - 1;
        double line = atEnd ? offset + viewport : offset + viewport * ReadingLine;
        int found = 0;
        for (int i = 0; i < tops.Count; i++)
            if (tops[i] <= line) found = i;
        return found;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
