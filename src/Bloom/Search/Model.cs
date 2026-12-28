using System;
using System.Collections.Generic;
using System.Windows.Media;

namespace Bloom.Search;

internal enum ItemKind
{
    App,
    Command,
    Setting,
    File,
    Folder,
    Url,
    WebSearch,
    Calc,
    Ai,
    Thread,
    Info,
    Clip, // clipboard history
    Quicklink,
    Process,
    Ocr,
    Lens,
    Group, // a favorites folder
    Window, // an open window (창 전환)
    Symbol, // an emoji or symbol to paste
    Toggle, // a system switch (dark mode, mute, Bluetooth …)
    Quick, // an AI action on text
}

/// How a row gets its icon: a shell item (app, file, AppsFolder entry), a glyph tile, or a ready image.
internal sealed class IconSpec
{
    public string? ShellPath; // parsing name for IShellItemImageFactory
    public string? CacheKey;
    public char Glyph;
    public bool Accent; // glyph drawn in the accent colour (AI, pairing)
    public string? Mono; // name icon: letters on a black tile

    /// For a row inside a preview whose fellows would all have the same icon (Ui\Preview\RowsCard.cs): words alone.
    public static readonly IconSpec None = new();

    public static IconSpec MonoOf(string letters) => new() { Mono = letters };

    public static IconSpec Shell(string path, string? key = null) => new() { ShellPath = path, CacheKey = key ?? path.ToLowerInvariant() };

    /// A picture's own thumbnail (clipboard images, folder icons), not its file-type icon.
    public static IconSpec Thumb(string path) => new() { ShellPath = path, CacheKey = Ui.Icons.ThumbPrefix + path.ToLowerInvariant() };

    public static IconSpec Of(char glyph, bool accent = false) => new() { Glyph = glyph, Accent = accent };

    /// A colour or gradient swatch (the colour picker).
    public Brush? Fill;

    public static IconSpec Swatch(Brush fill) => new() { Fill = fill };

    /// The swatch as a wide bar (a gradient's row in the colour and palette views), so the gradient reads across it.
    public bool Wide;

    public static IconSpec Bar(Brush fill) => new() { Fill = fill, Wide = true };

    /// An emoji or symbol drawn as the icon itself (emoji in colour through Ui.ColorEmoji, symbols in the UI font).
    public string? Text;
    public bool Emoji;

    public static IconSpec Symbol(string text, bool emoji) => new() { Text = text, Emoji = emoji };

    /// A small screen with a part of it filled (창 배치: where the window goes), as fractions of the screen.
    public System.Windows.Rect? Area;

    public static IconSpec Share(double x, double y, double w, double h) => new() { Area = new System.Windows.Rect(x, y, w, h) };

    /// An AI's mark in its colour (Ui.AiMark), by its kind: "claude", "chatgpt", "gemini", or "" for another AI.
    public string? Ai;

    public static IconSpec AiOf(string? kind) => new() { Ai = kind ?? "" };
}

internal sealed class ActionItem
{
    public string Title = "";
    public string? Keys; // shortcut label, e.g. "Ctrl+Enter"
    public string? SideLabel; // the short label on a selected result instead of its full action title
    public string? Note { get; init; } // faint words at the right of a popup menu row
    public char Glyph;
    public bool On; // what the line names is so now: a tick at its end, beside its own symbol
    public bool Danger;
    public ActionGroup Group;
    /// The part of the menu it stands in: what cannot be undone is always in the last one.
    public ActionGroup Part => Danger ? ActionGroup.Danger : Group;
    public Action Run = () => { };
    /// Keep the launcher open after the action (toggles, copy with feedback, …).
    public bool StayOpen;
}

internal sealed class ResultItem
{
    public string Id = ""; // stable: favorites and usage key on it
    public ItemKind Kind;
    public string Title = "";
    public string? Subtitle;
    public bool FolderLine; // the subtitle is a folder: too long for its line it is cut at its front (Ui\Controls\FolderText.cs)
    public string? Accessory;
    public string? Keyword; // the whole word on one cap, even when it contains a plus sign
    public bool AccessoryWarn; // the accessory says that something waits for the user (changes not committed): in the warning colour
    public string? AccessoryKeys; // the keys that run it from anywhere in the list, as key caps in the accessory's place ("Shift+Tab")
    public Func<string>? Live; // an accessory that changes every second (a timer's time left)
    public ActionItem? Side; // a button on the row while it is selected (관리자로 실행); also in the 더보기 menu
    public Action<string, bool>? MoveTo; // dragged in its list (RowReorder): put before, or after (true), the item with that id
    public string? DragPath; // a program: the shell path its row is dragged out as (RowDrag), onto the taskbar or the desktop
    public string? Tip; // what the row says when pointed at, for what its line has no room for
    public IconSpec Icon = new();
    public int Score;
    public object? Data;

    /// The primary action (Enter). Its label is shown in the footer.
    public string PrimaryLabel = Tr("열기", "Open");
    public char PrimaryGlyph; // Enter's symbol in the menu, where neither the item's own nor the one for opening says it
    public Action? Run;
    public bool StayOpen;

    /// Extra actions for the action panel; the primary one is put first automatically.
    public Func<List<ActionItem>>? MoreActions;

    /// The right-hand preview built on the UI thread; may use UI-owned brushes or other WPF objects.
    public Func<Detail>? Detail;

    /// File-backed preview read on a worker. Capture value snapshots only; do not create/access WPF objects here.
    public Func<Detail>? ReadDetail;

    /// The quiet buttons under its preview, in their order. Each is one of MoreActions too, so its keys and 더보기 have it.
    public Func<List<ActionItem>>? Steps;

    /// An app a search found: its windows open now, front to back (App\Engine\Engine.AppWindows.cs).
    public List<OpenWindow>? Windows;

    /// What its preview is drawn from when that is more than its id (a clip, pinned or not): another key draws it anew.
    public string? PreviewKey;

    /// For favorites: how to rebuild this item from a stored entry.
    public Core.Favorites.Entry? AsFavorite;

    public bool Pinnable => AsFavorite is not null;

    // calculator card
    public string? CalcExpr, CalcValue, CalcDetail;
    public string? CalcCaption; // under the left side (null: 수식)
}

internal sealed class Section
{
    public string? Title;
    public EmptyWords? Empty; // in place of rows, never a result to select
    public string? Note; // right-aligned small text on the header (counts, status)
    public bool Strip; // the favorites or the most opened apps: a row of icons (Ui\Controls\FavStrip.cs), no rows
    public int StripCut; // … how many of its items are the first block's where it is both of them (HomeParts); 0: one alone
    public bool Cells; // its rows side by side in one row, at the top of a view with a stage (the colour view's values)
    public bool Grid; // its items as pictures side by side in lines (the emoji view, Launcher.Grid.cs), no rows
    public string? Tab; // … its name among the groups over the list, where that is shorter than the title
    public bool WindowPlaces; // the window layout's places as small pictures, its groups side by side (Launcher.Places.cs)
    public System.Func<System.Windows.FrameworkElement>? Widget; // a home block drawn as is (usage, week), no rows
    public System.Func<System.Windows.Controls.Panel, System.Windows.Controls.Panel>? Place; // where it goes in a view that is not one list down (Ui\ToolViews\ViewBoard): given the list, makes its place and returns the panel its rows go into
    public string? WidgetKey; // only for a widget whose inputs fully determine its content (Launcher.SectionKey)
    public System.Collections.Generic.List<Section>? Layers;
    public string[]? LayerKeys;
    public Action<string>? TurnLayer;
    public string? HomeKey; // a home block (Core\Home.cs)
    public System.Collections.Generic.IReadOnlyList<string>? HomeParts; // … the blocks drawn as this one, in their order (the token blocks); null: HomeKey's alone
    public int HomeColumn; // … its column on a home of more than one (Core\Home.cs: one past those laid out stands in the last)
    public int HomeSpan = 1; // … how many columns wide it is (Home.Span)
    public double? HomeHeight; // … the height set for what stands under its header (Home.Height); null: its own
    public bool? HomeApart; // … on a plate of its own, or on that of the block above it (Home.SetApart); null: as its width has it
    public bool Collapsed; // … folded: only its header shows (no rows, widget or strip)
    public int HomeCount; // … a list block's rows as set (Home.Count; 0: not a list)
    public Core.HomeSurface Plate; // the ground it stands on
    public Core.HomeHead? Head; // … the line with its title there; null: as its kind has it (Ui\Home\HomeBlockView.cs)
    public System.Func<double, Core.HomeSpec>? Size; // … the rows it can show under it where its words have so much width, in dip; null: a list, one for each item
    public Action<Ui.HomeSpot>? PickRows; // where the keyboard list itself depends on the room (one column per day), before comparing a kept block
    public System.Func<Ui.HomeSpot, Ui.HomeBody>? Lay; // … and what it shows in the place it got; null: its first items, one under another
    public System.Func<System.Windows.Controls.Panel>? Rows; // a tool's own panel for rows, such as the quick starts in Timers
    public System.Func<System.Windows.FrameworkElement>? Choice; // a choice on the header (the token blocks' period)
    public string? ChoiceKey; // … and what is chosen there, for the kept home (Launcher.SectionKey)
    public System.Action? Reload; // a ↻ on the header (the AI usage block)
    public System.Action? Open; // a click on the header's title, while it does not fold the block (시스템: its view)
    public bool Fallback; // the root's "다른 곳에서 찾기": late results (files) with no section to follow go in before it
    public string? OrderKey; // a typed search's section the user orders (Core\ResultOrder.cs); null: it keeps its place
    public readonly List<ResultItem> Items = new();
    public bool Renderable => Lay is not null || Widget is not null || Items.Count > 0 || Collapsed || Empty is not null;

    public Section(string? title, string? note = null)
    {
        Title = title;
        Note = note;
    }
}
