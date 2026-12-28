using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media;
using Bloom.Clip;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.App;

/// A clip beside the history: what was copied, a few facts about it and the steps one takes with it.
internal sealed partial class Engine
{
    /// What the preview needs of a clip, taken when its row is made: a picture or a file is read on a worker.
    private sealed record ClipPreview(string Kind, string? Text, string[] Files, string ImagePath,
        int Width, int Height, string? Source, DateTime CopiedAt, bool IsLink);

    private Search.Detail ClipDetail(ClipPreview e)
    {
        Search.Detail d;
        switch (e.Kind)
        {
            case "image":
                string path = e.ImagePath;
                d = new Search.Detail { Image = path, Shell = path, About = Tr("이미지", "Image") };
                d.Add(Tr("해상도", "Dimensions"), $"{e.Width} × {e.Height}");
                try
                {
                    d.Add(Tr("크기", "Size"), Size(new FileInfo(path).Length));
                }
                catch
                {
                    /* the PNG went away */
                }
                break;
            case "files" when e.Files is { Length: 1 } one:
                d = PathDetail(one[0], Directory.Exists(one[0]));
                break;
            case "files":
                d = new Search.Detail { Text = string.Join("\n", e.Files), Icon = IconSpec.Of(G.Folder), About = Tr($"파일 {e.Files.Length}개", $"{e.Files.Length} files") };
                break;
            default:
                d = ClipboardHistory.CopiedColor(e.Text ?? "") is { } color ? ColorClip(color) : TextDetail(e.Text ?? "", e.IsLink ? Tr("링크", "Link") : Tr("텍스트", "Text"));
                break;
        }
        // a clip has no name of its own (one file has): what it is stands for it, where it came from under that
        if (d.Title is null) (d.Title, d.About) = (d.About, CameFrom(e));
        else d.Add(Tr("가져온 곳", "Source"), e.Source);
        return d.Add(Tr("복사한 때", "Copied at"), WhenAt(e.CopiedAt));
    }

    /// The app a clip was copied in, when it is known, and how long ago.
    private static string CameFrom(ClipPreview e)
    {
        string ago = Ago(e.CopiedAt);
        return string.IsNullOrEmpty(e.Source) ? ago : Tr($"{e.Source}에서 {ago}", $"From {e.Source}, {ago}");
    }

    /// A copied colour code: the colour itself, with its two common ways of writing it.
    private static Search.Detail ColorClip(Color c) =>
        new Search.Detail { Fill = ClipSwatch(c), About = Tr("색", "Color") }.Add("HEX", ColorCss.Hex(c)).Add("RGB", ColorBook.Rgb(c));

    private static SolidColorBrush ClipSwatch(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    /// A text's preview: the text, its kind, how long it is (copied text, a snippet).
    private static Search.Detail TextDetail(string text, string kind)
    {
        int lines = ClipboardHistory.Lines(text);
        return new Search.Detail { Text = text, About = kind }
            .Add(Tr("글자 수", "Characters"), Tr($"{text.Length:#,0}자", $"{text.Length:#,0}"))
            .Add(Tr("줄 수", "Lines"), Tr($"{lines:#,0}줄", $"{lines:#,0}"));
    }

    // ── its steps, under the preview and in 더보기 ───────────────────────────────────────────────
    /// The three under the preview: pin it, what its kind is for (a text kept as a snippet, a link, picture or file
    /// opened), and copy it without pasting.
    private List<ActionItem> ClipSteps(ClipEntry e, string? url)
    {
        var steps = new List<ActionItem> { ClipPin(e) };
        if ((ClipOpen(e, url) ?? ClipSave(e)) is { } own) steps.Add(own);
        steps.Add(ClipCopy(e));
        return steps;
    }

    private ActionItem ClipCopy(ClipEntry e) => new() { Title = Tr("복사만 하기", "Copy only"), Keys = "Ctrl+Enter", Glyph = G.Copy, Run = () => host.Clipboard.Put(e) };

    private ActionItem ClipPin(ClipEntry e) => new()
    {
        Title = e.Pinned ? Tr("고정 해제", "Unpin") : Tr("위에 고정", "Pin to top"),
        SideLabel = e.Pinned ? null : Tr("고정", "Pin"),
        Keys = "Ctrl+D",
        Glyph = e.Pinned ? UnpinGlyph : PinGlyph,
        Group = ActionGroup.Item,
        StayOpen = true,
        Run = () =>
        {
            host.Clipboard.SetPinned(e, !e.Pinned);
            host.Window.Refresh(true);
        },
    };

    /// Where a link, a picture or copied files open; null for words.
    private static ActionItem? ClipOpen(ClipEntry e, string? url) => e switch
    {
        _ when url is not null => new() { Title = Tr("브라우저에서 열기", "Open in browser"), Glyph = G.Globe, Run = () => Browser.Web.Open(url) },
        { Kind: "image" } => new() { Title = Tr("이미지 열기", "Open image"), Glyph = G.NewWindow, Run = () => Launch.Open(ClipboardHistory.ImagePath(e)) },
        { Kind: "files", Files: { Count: > 0 } files } => new() { Title = Tr("파일 위치 열기", "Open file location"), Glyph = G.Folder, Run = () => Launch.Reveal(files[0]) },
        _ => null,
    };

    private ActionItem? ClipSave(ClipEntry e) => e is { Kind: "text", Text: { } text } && !string.IsNullOrWhiteSpace(text)
        ? new() { Title = Tr("상용구로 저장", "Save as snippet"), Glyph = KindGlyph(SnippetKind), StayOpen = true, Run = () => SaveSnippet(text) }
        : null;
}
