using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Bloom.Board.Core;

/// The kinds of card. Stored by name; a build that meets a name it does not know keeps that card hidden and intact
/// (BoardReducer.TryRead), so a new kind only ever goes at the end.
[JsonConverter(typeof(JsonStringEnumConverter<BoardItemKind>))]
internal enum BoardItemKind
{
    Image,
    ColorToken,
    Compare,
    Typo,
    FilePin,
    Markdown,
    Sticky,
    AiTask,

    /// A live card (BoardUi).
    Ui,
}

/// Where a file pin's bytes are: copied into the board's assets, or left where they are on this PC.
[JsonConverter(typeof(JsonStringEnumConverter<FilePinStorageMode>))]
internal enum FilePinStorageMode
{
    Embedded,
    LocalPath,
}

/// Who is editing a Markdown card, until when (Unix ms); others see it as taken until the lease runs out.
internal sealed class EditingLease
{
    public string ActorId { get; set; } = "";

    public string Nickname { get; set; } = "";

    public long LeaseUntilUtcMs { get; set; }

    public bool IsHeld(long nowUtcMs) => nowUtcMs < LeaseUntilUtcMs;
}

/// A card. The fields every card has, plus the payload of its kind (the property named after the kind; the others
/// stay null). Times are Unix milliseconds; UpdatedAt and DeletedAt are set by the reducer from the ops' stamps.
internal sealed class BoardItem : IBoardEntity
{
    public string Id { get; set; } = "";

    public BoardItemKind Kind { get; set; }

    public double X { get; set; }

    public double Y { get; set; }

    public double W { get; set; }

    public double H { get; set; }

    /// Stacking order; fractional so a card can go between two others without renumbering.
    public double Z { get; set; }

    /// Degrees.
    public double Rotation { get; set; }

    /// Pinned in place (압정).
    public bool Locked { get; set; }

    public string? FrameId { get; set; }

    public long CreatedAt { get; set; }

    public long UpdatedAt { get; set; }

    public long? DeletedAt { get; set; }

    public BoardImage? Image { get; set; }

    public BoardColorToken? ColorToken { get; set; }

    public BoardCompare? Compare { get; set; }

    public BoardTypo? Typo { get; set; }

    public BoardFilePin? FilePin { get; set; }

    public BoardMarkdown? Markdown { get; set; }

    public BoardSticky? Sticky { get; set; }

    public BoardAiTask? AiTask { get; set; }

    public BoardUi? Ui { get; set; }

    /// A new card of the kind with a fresh id and an empty payload of its kind.
    public static BoardItem Create(BoardItemKind kind, long? nowUtcMs = null)
    {
        long now = nowUtcMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var item = new BoardItem { Id = Guid.NewGuid().ToString("N"), Kind = kind, W = 240, H = 160, CreatedAt = now, UpdatedAt = now };
        switch (kind)
        {
            case BoardItemKind.Image: item.Image = new BoardImage(); break;
            case BoardItemKind.ColorToken: item.ColorToken = new BoardColorToken(); break;
            case BoardItemKind.Compare: item.Compare = new BoardCompare(); break;
            case BoardItemKind.Typo: item.Typo = new BoardTypo(); break;
            case BoardItemKind.FilePin: item.FilePin = new BoardFilePin(); break;
            case BoardItemKind.Markdown: item.Markdown = new BoardMarkdown(); break;
            case BoardItemKind.Sticky: item.Sticky = new BoardSticky(); break;
            case BoardItemKind.AiTask: item.AiTask = new BoardAiTask(); break;
            case BoardItemKind.Ui: item.Ui = new BoardUi { SurfaceId = Guid.NewGuid().ToString("N") }; break;
        }
        return item;
    }
}

/// View-only image filters, drawn locally.
[JsonConverter(typeof(JsonStringEnumConverter<ImageFilter>))]
internal enum ImageFilter
{
    Normal,
    ValueL,
    FlipH,
    FlipV,
    Protan,
    Deutan,
    Tritan,
}

/// An image kept in the board's assets.
internal sealed class BoardImage
{
    public string AssetHash { get; set; } = "";

    /// The asset's extension (assets\<hash>.<ext>).
    public string Extension { get; set; } = "png";

    public int OriginalWidth { get; set; }

    public int OriginalHeight { get; set; }

    /// The picture's main colours (BoardImagePalette), largest share first; the host's to write, never a guest's.
    public List<string> PaletteHex { get; set; } = [];

    public ImageFilter Filter { get; set; }

    /// The card's title in place of "이미지 W×H" (a taste canvas piece's name); null for a plain picture.
    public string? Caption { get; set; }

    /// The nickname of the guest who put the picture on a shared board, written by the host; null for one added on the
    /// host's PC.
    public string? AddedBy { get; set; }
}

[JsonConverter(typeof(JsonStringEnumConverter<ColorSourceMode>))]
internal enum ColorSourceMode
{
    Seed,
    Frame,
    Selection,
}

/// A foreground and background colour checked together.
internal sealed class BoardColorPair
{
    public string FgHex { get; set; } = "";

    public string BgHex { get; set; } = "";
}

/// A colour token card: an OKLCH 50–950 scale from a seed, a frame or the selection.
internal sealed class BoardColorToken
{
    public ColorSourceMode SourceMode { get; set; }

    public string SeedHex { get; set; } = "";

    public List<int> ScaleSteps { get; set; } = [50, 100, 200, 300, 400, 500, 600, 700, 800, 900, 950];

    public List<string> PaletteHex { get; set; } = [];

    public BoardColorPair? SelectedPair { get; set; }
}

[JsonConverter(typeof(JsonStringEnumConverter<CompareMode>))]
internal enum CompareMode
{
    Split,
    Diff,
}

/// Two images side by side or differenced.
internal sealed class BoardCompare
{
    public string AssetHashA { get; set; } = "";

    public string ExtensionA { get; set; } = "png";

    public string AssetHashB { get; set; } = "";

    public string ExtensionB { get; set; } = "png";

    public CompareMode Mode { get; set; }

    /// 0–1, where the split line is.
    public double SplitRatio { get; set; } = 0.5;
}

/// A type specimen: an installed family, or a font file kept in the assets.
internal sealed class BoardTypo
{
    public string? FontFamily { get; set; }

    public string? AssetHash { get; set; }

    public string? AssetExtension { get; set; }

    public string SampleText { get; set; } = "";

    public double FontSize { get; set; } = 32;

    public double LineHeight { get; set; } = 1.4;

    public double LetterSpacing { get; set; }
}

/// A file on the board: embedded (assets\<Sha256>.<Extension>) or linked where it is on this PC.
internal sealed class BoardFilePin
{
    public string FileName { get; set; } = "";

    /// Lower case, no dot.
    public string Extension { get; set; } = "";

    public long Bytes { get; set; }

    /// Set when the bytes are (or were) embedded.
    public string? Sha256 { get; set; }

    public FilePinStorageMode StorageMode { get; set; }

    /// The file on this PC. Host only: never shared.
    public string? LocalPath { get; set; }

    public string? PreviewThumbHash { get; set; }
}

/// A Markdown card, optionally tied to a .md file on this PC.
internal sealed class BoardMarkdown
{
    public string Title { get; set; } = "";

    public string Text { get; set; } = "";

    /// The .md file it edits in both directions. Host only: never shared.
    public string? LinkedMdPath { get; set; }

    public bool ExpandedInDocView { get; set; }

    public EditingLease? EditingBy { get; set; }
}

[JsonConverter(typeof(JsonStringEnumConverter<StickyColor>))]
internal enum StickyColor
{
    Amber,
    Rose,
    Mint,
    Sky,
    Lavender,
    Neutral,
}

internal sealed class BoardSticky
{
    public string Text { get; set; } = "";

    public StickyColor ColorSlot { get; set; }
}

[JsonConverter(typeof(JsonStringEnumConverter<AiTaskSource>))]
internal enum AiTaskSource
{
    Lab,
    Chat,
    ExternalThread,
}

[JsonConverter(typeof(JsonStringEnumConverter<AiTaskStatus>))]
internal enum AiTaskStatus
{
    Running,
    NeedsApproval,
    Question,
    Done,
    Failed,
}

/// An AI job tied to the board: where it runs, how far it got, and the cards it read and made.
internal sealed class BoardAiTask
{
    public AiTaskSource SourceKind { get; set; }

    public string? LabKind { get; set; }

    public string? ThreadId { get; set; }

    public AiTaskStatus Status { get; set; }

    public string Summary { get; set; } = "";

    public List<string> ResultItemIds { get; set; } = [];

    public List<string> SourceItemIds { get; set; } = [];

    /// The 디자인 실험실 session a lab task card follows (LabSession.Id); null on other cards and on older boards. Host
    /// only: never shared.
    public string? LabSessionId { get; set; }

    /// The session's results already placed as cards (each a path relative to the session folder, no folder of this
    /// PC), so a result is placed once, also after a restart. Shared like the card's other bookkeeping: the host writes it
    /// with its own ops (BoardManager.ApplySystem), which drop host-only fields.
    public List<string> PlacedLabResults { get; set; } = [];
}
