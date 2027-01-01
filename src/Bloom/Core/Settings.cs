using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Threading;

namespace Bloom.Core;

internal sealed class Settings
{
    // Keep settings added by a newer Bloom across a save by this one.
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }

    public string Theme { get; set; } = "system"; // system | light | dark
    public string Language { get; set; } = "auto"; // auto (Windows' display language) | ko | en | ja | zh — read once per run (Core\Lang.cs)
    public bool? Onboarded { get; set; } // the first-run screens were seen (null: a settings file from before they existed)

    /// The tutorial pages this user has been through (TutorialSteps ids). Null in settings written before the ids existed.
    public List<string>? TutorialSeen { get; set; }

    public string IconStyle { get; set; } = "tile"; // favorites' picture icons: soft (rose tint) | tile (Bloom's neutral tile) | card (raised card) | black
    public string Accent { get; set; } = "gray"; // Ui.Accents key: gray | rose | lavender | sky | mint | tangerine | lemon | custom
    public string? AccentCustom { get; set; } // "#RRGGBB" for Accent = "custom"
    public string UiStyle { get; set; } = Ui.UiStyle.DefaultKey; // UiStyle.Normalize also accepts older style names.
    public bool WinKey { get; set; } = true;
    public bool WinKeyAdmin { get; set; } // the Win key over apps run as administrator: the elevated helper (App\ElevatedWinKey.cs)
    public bool AltSpace { get; set; } = true;
    public string OpenHotkey { get; set; } = "off"; // one more key that opens Bloom, of the user's own (off at first: no keys taken from other apps unasked)
    public bool Autostart { get; set; } = true;
    public bool UpdateCheck { get; set; } = true; // one look at GitHub Releases a little after each start (App\Updates.cs)
    public bool AutoBackup { get; set; } = true; // 자동 백업: a copy of the settings, notes and chats once a day, on this PC (Core\AutoBackup.cs)
    public bool FilesInRoot { get; set; } = true;
    public bool EmbeddedEverything { get; set; } = true; // 내장 Everything: Bloom's own when the user's isn't running (Search\EmbeddedEverything.cs)
    public bool EverythingWork { get; set; } // 내장 Everything: recycle bins, temporary files, node_modules, .git and Unity's caches indexed too (Search\EverythingIni.Work)
    public bool EverythingCardShown { get; set; } // its one card after the first index has shown
    public bool WindowsInRoot { get; set; } = true; // open windows whose title matches show among the search results
    public List<string>? ResultOrder { get; set; } // 검색 결과 순서: the typed search's sections by key (Core\ResultOrder.cs); null = the default order
    public bool LearnQueries { get; set; } = true; // what was picked for what was typed ranks first next time (Core\QueryMemory.cs)
    public string WindowsHotkey { get; set; } = "off"; // 창 전환 straight from anywhere
    public string EmojiHotkey { get; set; } = "off"; // 이모지 · 기호
    public string QuickHotkey { get; set; } = "ctrl+alt+a"; // AI 빠른 동작 on the selected text
    public string ChatHotkey { get; set; } = "ctrl+alt+c"; // the AI 채팅 window: open / bring forward / tuck away
    public string BoardHotkey { get; set; } = "off"; // 보드: the board in front, else the latest, else a new one (off at first: no keys taken from other apps unasked)
    public double BoardChatWidth { get; set; } = 340; // the board window's chat column as last dragged wide, in dip (Ui\Board\BoardChatColumn.cs keeps it in its range)
    public bool BoardSideFolded { get; set; } // the board window's left side (the board list and the outline) folded to its tab
    public List<ItemKey> ItemKeys { get; set; } = new(); // shortcuts given to single items (Core\ItemKeys.cs)
    public string WebBrowser { get; set; } = "default"; // default | a Browser.Web.Installed key — where searches and links open
    public string SearchEngine { get; set; } = "google"; // Browser.Web.Engines key
    public List<string> BookmarkFolders { get; set; } = new(); // 북마크 폴더: browser data folders added to Browser.Bookmarks' own list
    public bool SiteIcons { get; set; } = true; // 사이트 아이콘 받기: shortcut rows show each site's own icon (Browser.Favicons)
    public string AiProvider { get; set; } = "claude"; // claude | chatgpt | omp | api: the side new conversations use
    public string OmpChatModel { get; set; } = ""; // omp: "provider/model" for the chat (`omp models`); empty = omp's own default model
    public string OmpChatEffort { get; set; } = "medium"; // omp: off | minimal | low | medium | high | xhigh | max (fitted to the model's levels)
    public string OmpFastModel { get; set; } = ""; // omp: translation and AI 빠른 동작; empty = omp's own default model
    public string OmpFastEffort { get; set; } = "off";
    public bool OmpSearch { get; set; } = true; // omp chats may search the web (their only tool of omp's own)
    public List<Ai.OmpModel> OmpModels { get; set; } = new(); // omp: the user's own model list (Ai\OmpModelList.cs); empty = the menus show omp's own default model only
    public string? ApiModel { get; set; } // API: an AiModels.Api id ("api:<provider>:<model>"); null = none picked yet
    public string ApiEffort { get; set; } = "auto"; // API: auto (none sent) or a level the provider takes (ApiProviders)
    public string AiModel { get; set; } = Ai.ClaudeModel.Default; // Claude: a value the account lists (Ai.ClaudeCatalog) or an alias; "default" = the account's recommended model
    public string AiEffort { get; set; } = "fast"; // Claude: fast (thinking off) | low | medium | high | xhigh | max
    public string? GptModel { get; set; } // ChatGPT: a Codex model slug; null = Codex's own default
    public string GptEffort { get; set; } = "low"; // ChatGPT: the model's reasoning levels (low … ultra)
    public string? LabProvider { get; set; } // 디자인 실험실: claude | chatgpt | omp | api; null = the chat's side (Lab\LabAiChoice.cs)
    public string? LabModel { get; set; } // an AiModels id; null = Opus on Claude, else the side's default model
    public string? LabEffort { get; set; } // a level the model takes; null = high
    public bool TabContinuesLastThread { get; set; } = true;
    public bool QuickAiComposer { get; set; } // Quick AI: a multiline editor below the conversation instead of the search line
    public string? SeenVersion { get; set; } // the version whose 바뀐 점 has opened (a first run: the one it started as): a newer one shows them once (ReleaseNotes)
    public bool GpuDrawing { get; set; } // WPF draws with the GPU; off = software drawing, ~30 MB less, read at start. Off by default: GPU drawing froze the whole screen for seconds on one PC, software drawing kept the same fps there
    public int AiIdleMinutes { get; set; } = 10; // a chat's CLI closes after this long unused (its memory back); 0 = stays open
    public bool AiTitles { get; set; } = true; // the AI names each task "[◆ Opus • Code ] …" (ChatTitles)
    public bool T3Link { get; set; } = true; // T3 Code 연결: the add-ons (Run Card, PillTaskbar) send to, answer and stop T3 Code's threads through Bloom (Ai\T3Agent.cs); off = no call to T3 at all
    public string? T3Pick { get; set; } // the model last picked for a new T3 thread: an AiModels.T3 id ("t3:<instance>/<model>"); null = none yet
    public string? T3Project { get; set; } // last explicit pick for older builds; new drafts follow T3's latest project
    public bool AiViaT3 { get; set; } // AI 채팅에 T3 사용: new chats and 빠른 AI run as T3 Code threads (Ai\T3Session.cs) while T3Link is on; off = Bloom runs the CLIs itself
    public bool UsageFromT3 { get; set; } // T3에서 사용량 받기: the accounts T3 Code runs show the limits T3 reports (Ai\T3Usage.cs) and Bloom asks those no more
    public bool AiTools { get; set; } = true; // Claude chats get Bloom's MCP tools (actions asked in the chat first)
    public bool AiToolsGpt { get; set; } = true; // ChatGPT (Codex) chats get them too (Bloom asks in the chat itself)
    public bool AiToolsApi { get; set; } = true; // API chats get them too, as a function (Bloom asks in the chat itself)
    public bool AiToolsOmp { get; set; } = true; // omp chats get them too, through .omp/mcp.json (Bloom asks in the chat itself)
    public Dictionary<string, string> Permissions { get; set; } = new(); // 설정 > PC 작업 · MCP > 권한: action → ask | allow | off; missing = ask (Core\ToolPermissions.cs)
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? ApiFileTools { get; set; } // a settings file from before 권한: its switch off reads once as the four file and command actions off
    public List<string> AiToolsOff { get; set; } = new(); // BloomTools groups the AI may not use: look | open | files | clip
    public List<string> McpOn { get; set; } = new(); // other MCP servers the chats may use: "source|name" (Ai\McpCatalog.cs)
    public List<string> McpFiles { get; set; } = new(); // .mcp.json files brought in on 설정 > PC 작업 · MCP
    public List<string> FeaturesOff { get; set; } = new(); // Core\Features.cs keys switched off in 설정 > 기능
    public List<string> AddonsOn { get; set; } = new(); // add-ons whose host Bloom starts (Addons\Addons.cs); empty after an install = all off
    public List<string> AddonsConfirmed { get; set; } = new(); // add-ons whose first-switch-on notice (a separate program, its license) was accepted

    public string? ClaudePath { get; set; }
    public string? CodexPath { get; set; }
    public string? OmpPath { get; set; } // omp.exe; null = the PATH
    public string? AgyPath { get; set; } // agy.exe; null = %LOCALAPPDATA%\agy\bin or PATH
    public List<HomeWidget>? Home { get; set; } // the empty view's blocks, in order (Core\Home.cs)
    public PreviousHome? PreviousHome { get; set; } // 쓰던 홈 in 홈 편집's drawer; null = no home has been left for a finished one
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, bool>? HomeCommands { get; set; } // the 명령 block's picks over its defaults: command id → listed (Core\HomeCommands.cs); null = untouched
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? SidebarCommands { get; set; } // the launcher's sidebar entries, in order (Core\SidebarCommands.cs); null = untouched, empty = none
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? SystemParts { get; set; } // the system window's parts, in order, by key (App\Pc\PcPart.cs); null = the usual ones; keys of a newer Bloom stay in it
    public int UsageMinutes { get; set; } = 10; // the home's AI usage: asked of Claude Code / Codex every 5 or 10 minutes (App\AiUsage.cs)
    public bool UsageLeft { get; set; } // the usage cards count what's left ("68% 남음", the bar shrinking) instead of what's used
    public string UsageTag { get; set; } = "none"; // 이름표 beside the taskbar's usage: none | name | plan (the usage file's "tag")
    public string UsageLogo { get; set; } = "brand"; // 아이콘 색 of the picked logos, home cards and taskbar alike: brand | mono
    // A missing key predates the shared gauge. Keep it distinct from an explicit thin line until Load.
    private string? gaugeShape;
    public string GaugeShape { get => gaugeShape ?? "line"; set => gaugeShape = value ?? "line"; } // line | ruler (GaugeShapes)
    public string UsageShape { get; set; } = "gauge"; // how the home draws the usage, whatever its style: gauge (as GaugeShape has it) | number | edge (Ui\Home\UsageShapes.cs); the taskbar has its own
    public string UsageLayout { get; set; } = "auto"; // how several accounts stand there: auto (as the block has the room) | lines (one under another) | beside (Ui\Home\UsageLayouts.cs)
    public bool UsageEveryLimit { get; set; } = true; // with the gauge each of an account's limits has one there; off: the main one alone, the others in small words where there is room
    public bool ExportUsage { get; set; } // the usage also goes to a file other programs may read (Ai\UsageExport.cs); the lookups then run even with the home block off
    public bool GeminiThirdPartyUsage { get; set; } // also show Antigravity's Claude & GPT pool limits on the Gemini card (2 lines per page)
    public List<AiAccount> AiAccounts { get; set; } = new(); // whose usage the home shows (Core\AiAccounts.cs); the two defaults are added on read
    public string ClaudeChatAccount { get; set; } = "claude"; // the AiAccount id AI chat, Bloom Lens and translation use for Claude
    public string GptChatAccount { get; set; } = "chatgpt"; // … and for ChatGPT (Codex)
    public string ChatGptUsage { get; set; } = "cli"; // cli (Codex's app-server per account) | light (one HTTPS request with the account's Codex sign-in, Ai\ChatGptLight.cs)
    public bool ClipHistory { get; set; } = true;
    public bool LabOn { get; set; } = true; // 디자인 실험실: its sidebar entry and launcher commands (Lab\)
    public int ClipKeepMinutes { get; set; } = 30 * 24 * 60; // how long unpinned entries stay; 0 = for good (pinned ones always stay)
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? ClipKeepDays { get; set; } // a settings file from before minutes: read once into ClipKeepMinutes
    public List<string> ClipSkipApps { get; set; } = new(); // apps whose copies are not kept, by the name the history gives them (ClipEntry.Source)
    public string ClipHotkey { get; set; } = "ctrl+alt+v"; // off | ctrl+alt+v | ctrl+shift+v
    public string SnippetHotkey { get; set; } = "off"; // the clipboard view's 상용구 tab straight from anywhere (off at first: no keys taken from other apps unasked)
    public bool TimerSound { get; set; } = true; // a due timer / reminder rings (Windows Alarm01) besides the card
    public string ColorHotkey { get; set; } = "off"; // the colour picker straight from anywhere
    public bool ColorCopy { get; set; } = true; // a picked colour's HEX goes to the clipboard at once
    public string ColorHexStyle { get; set; } = ColorCodes.HexUpper; // the HEX Bloom copies: upper (#E05A8A) | lower (#e05a8a) | bare (E05A8A)
    public string ColorAfterPick { get; set; } = ColorCodes.OpenAfterPick; // after a screen pick: open (the colour view) | copy (HEX copied, launcher left closed)
    public string PaletteOrder { get; set; } = SwatchOrder.Kept; // 컬러 팔레트's order, the last one picked in the view: share | smooth | light | hue (SwatchOrder)
    public string LensHotkey { get; set; } = "ctrl+alt+l"; // Bloom Lens: pick an area → what to do with it
    public string AskHotkey { get; set; } = "off"; // Bloom Lens straight to "AI에게 묻기"
    public string LiveHotkey { get; set; } = "off"; // Bloom Lens straight to live translation
    public string CaptureHotkey { get; set; } = "off"; // Bloom Lens straight to "캡처" (the picture to the clipboard)
    public bool CaptureQuickSave { get; set; } // 캡처 바로 저장: 저장 writes into CaptureFolder at once, the file dialog moves to 다른 이름으로 저장
    public string? CaptureFolder { get; set; } // … the folder; null = Windows' Screenshots (Core\CaptureFolder.cs)
    public string RecordHotkey { get; set; } = "off"; // 화면 녹화: pick an area to record; pressed again while recording, it stops
    // 화면 녹화 takes in what the PC plays (picked on its bar, kept); on at first. Stored under a new name: the old
    // "recordSystemAudio" was written as false into every settings file whether or not it was picked, so each one
    // starts once with the sound on and the old key is left unread
    [JsonPropertyName("recordSystemSound")] public bool RecordSystemAudio { get; set; } = true;
    public bool RecordMic { get; set; } // and the microphone (off at first)
    public string OcrHotkey { get; set; } = "ctrl+alt+o"; // Bloom Lens straight to "글자 복사"
    public string TranslateHotkey { get; set; } = "ctrl+alt+t"; // Bloom Lens straight to "번역"
    public string OcrLanguage { get; set; } = "auto"; // auto (Ocr.Automatic) | an OcrLanguages tag; older recognizer tags ("en-US") still read (OcrLanguages.Find)
    public string OcrEngine { get; set; } = "rapid"; // rapid (built-in RapidOCR, Windows OCR when it can't) | windows (Windows OCR only)
    public bool OcrCopy { get; set; } = true; // recognized text goes to the clipboard at once
    public string DrawTool { get; set; } = "pen"; // last drawing tool in hand (DrawLayer.InHand), never the eraser
    public int DrawPenColor { get; set; } // 0 red · 1 yellow · 2 blue · 3 green
    public int DrawMarkColor { get; set; } = 1;
    public int DrawPenSize { get; set; } = 1; // 0 thin · 1 medium · 2 thick
    public int DrawMarkSize { get; set; } = 1;
    public bool DrawToolsOpen { get; set; } // its tools, colours and sizes show from the start: as 그리기 was last left
    public string TranslateProvider { get; set; } = "claude"; // claude (Haiku) | chatgpt | api
    public string? TranslateApiModel { get; set; } // an AiModels.Api id; null = the first API model listed
    public string TranslateApiEffort { get; set; } = "auto"; // auto (none sent) or a level the provider takes
    public string? TranslateGptModel { get; set; } // a Codex slug; null = the lightest in the catalog
    public string TranslateClaudeModel { get; set; } = "haiku"; // a Claude model as AiModel holds one; Haiku by default, the lightest
    public string TranslateClaudeEffort { get; set; } = "fast"; // fast (thinking off) … max; Haiku has none
    public string TranslateGptEffort { get; set; } = "minimal"; // fitted to the model's lowest it takes
    public string TranslateTo { get; set; } = "auto"; // auto (Korean → English, else → Korean; Translator.TargetFor) | an OcrLanguages tag
    public bool TranslateCover { get; set; } = true; // 제자리 번역: the translation over the original text (번역 창's 덮기, D)
    public string TranslateWay { get; set; } = "ai"; // 번역 방식: ai (the OCR's text to the AI) | lens (the picture to Google Lens; Ocr.GoogleLens)
    public bool LensConsent { get; set; } // Google 렌즈's risks shown and agreed to (LensConsent), asked once
    public double LiveSeconds { get; set; } = 1.5; // realtime translation: how often the area is read
    // 알림: Claude Code / Codex turns and plan limits as cards in a screen corner (App\Notices.cs)
    public bool Notices { get; set; } = true;
    public string NoticeSpot { get; set; } = "taskbar-center"; // taskbar-center | top-left | top-center | top-right | bottom-left | bottom-center | bottom-right | free
    public double NoticeX { get; set; } = 0.5; // free: along the room the work area leaves the cards, 0 left … 1 right (Ui\NoticePlacement)
    public double NoticeY { get; set; } = 0.5; // free: 0 top … 1 bottom
    public string NoticeSize { get; set; } = "m"; // s | m | l | xl
    public int NoticeSeconds { get; set; } = 6; // how long a card stays (승인 대기 stays while it waits)
    public string NoticeSound { get; set; } = "m"; // off | s | m | l (volume)
    public bool NoticeStart { get; set; } = true; // 진행 중: a turn started (what it works on)
    public bool NoticeDone { get; set; } = true; // 작업 완료
    public bool NoticeWaiting { get; set; } = true; // 승인 대기
    public bool NoticeApprove { get; set; } // 알림 카드에서 승인 (App\ClaudeApprovals): Bloom's hook in Claude Code's settings.json while on
    public bool NoticeLimit { get; set; } = true; // 한도 임박 · 소진 (20 % left, used up)
    public bool NoticeRecover { get; set; } = true; // 한도 복구 (a low limit back after its reset)
    public bool NoticeWindows { get; set; } // Windows 알림: other apps' banners as cards (App\WindowsToasts, with PillTaskbar)
    public bool QuietHours { get; set; } // 조용한 시간: only approvals show a card from QuietFrom to QuietTo (Core\QuietHours.cs)
    public int QuietFrom { get; set; } = 23 * 60; // minutes of the day
    public int QuietTo { get; set; } = 8 * 60;
    public string NoticeClick { get; set; } = "app"; // 카드를 누르면: app (the session's window) | taskbar (its chat in PillTaskbar, Addons\TaskbarChat)
    // 애니메이션 (Ui\Theme\Motion.cs)
    public string Animation { get; set; } = "system"; // system (Windows' animation effects) | on | reduced (fades only) | off
    public int AnimationFps { get; set; } // 0 = the screen's own rate | 30 | 60
    public string Transparency { get; set; } = "system"; // system (Windows' transparency effects) | off (solid, lighter on the GPU)
    public int GlassTransparency { get; set; } = 30; // 설정 > 테마 > 창 투명도: how much of the screen behind the glass lets through (15 … 100; Ui\Theme\GlassLook.cs)
    public int? CardTransparency { get; set; } // 홈 편집 > 홈 전체 > 카드 투명도, percent; null = as the style and the glass have it (Ui\Theme\Palette.Cards.cs)
    public double Scale { get; set; } = 1; // 설정 > 테마 > 글자와 창 크기: 0.8 … 2.25 (Ui\Theme\Theme.cs Zoom)
    public int MdTextSize { get; set; } = MdTextDefault; // 메모 and 문서's text, Markdown or being written: Ctrl+wheel, Ctrl+0 back to the default (Ui\MdPane.cs)
    public const int MdTextMin = 10, MdTextMax = 28, MdTextDefault = 14;
    public bool ChatMaximized { get; set; } = true; // the AI chat window opens maximized; unmaximized, it opens at ChatBounds (Ui\Chat\ChatWindow.Place.cs)
    public double[]? ChatBounds { get; set; } // its last normal left, top, width and height in dip; null = centred at its default size
    public int[] DocSize { get; set; } = { 760, 720 }; // the last document window's width and height (Ui\DocWindow.cs): dip at 100 % (Scale multiplies it)
    public List<ToolPlace> Tools { get; set; } = new(); // the open tool windows (Ui\Tools\ToolDock.cs)
    // 미니 플레이어 (Music\MusicPlayer.cs)
    public string PlayerMode { get; set; } = "direct"; // direct (Bloom plays the file) | jriver | foobar | musicbee (PlayerWays)
    public int PlayerVolume { get; set; } = 70; // 0 … 100, direct playing
    public string PlayerRepeat { get; set; } = "off"; // off | all | one (Music\PlayQueue.cs Repeat), direct playing
    public bool PlayerShuffle { get; set; } // 무작위, direct playing
    public string JriverAddress { get; set; } = ""; // JRiver's web service (MCWS); empty: http://localhost:52199. Its password is in ApiKeys (MusicPlayer.JriverKey)
    public string JriverUser { get; set; } = "";
    public string FoobarPath { get; set; } = ""; // foobar2000.exe; empty: found by itself (PlayerExe)
    public string MusicBeePath { get; set; } = ""; // MusicBee.exe; empty: found by itself
    public int MusicLeastMb { get; set; } // file search's 음악 leaves out files smaller than this many MB; 0 = none (Search\SmallMusic.cs)
    public int Width { get; set; } = DefaultWidth; // the launcher as last sized by hand: dip at 100 % (Scale multiplies it)
    public int Height { get; set; } = DefaultHeight;
    // 설정 > 테마 > 런처 창 크기 puts it back to these. A settings file always holds the size (every number is written), so a
    // launcher in use keeps its own when these change. The width leaves room for a search's preview (Launcher.ResultsSplitFrom),
    // the height for the home a first start shows, its favourites whole
    public const int DefaultWidth = 1184, DefaultHeight = 700;
    public bool HomeSidebarHidden { get; set; } = true;
    public string ToolTitleSize { get; set; } = "small"; // none | small | large
    public double HomeSplit { get; set; } = 0.5; // the home's left column's share when it has two, dragged between them (Ui\Controls\HomeColumns.cs)
    public double[]? HomeSplit3 { get; set; } // where the home's three columns part (two fractions of its width, left to right); null = even
    public int HomeRoom { get; set; } // modules available when the home was last arranged; zero before its first layout
    public int HomeWide { get; set; } = HomeGrid.Tracks; // how much of the window a centred page takes
    public int HomeColumnCount { get; set; } // one to three columns in the old format, zero before a choice

    [JsonIgnore] private static Saver? saver;
    [JsonIgnore] public static Settings Current { get; private set; } = new();

    /// The first read can run alongside WPF starting. Only Load publishes the settings and binds their saver to the UI.
    internal static Settings Read()
    {
        var settings = Json.Load<Settings>(Paths.In("settings.json"), out bool missing);
        if (missing) settings.Accent = "sky";
        settings.MoveOnboarded(!missing); // someone who already used Bloom doesn't get the first-run screens
        return settings;
    }

    public static void Load() => Load(null);

    internal static void Load(Settings? first)
    {
        saver?.Dispose();
        Current = first ?? Read();
        // the clipboard history was kept by days before it was kept by minutes
        if (Current.ClipKeepDays is { } days)
        {
            Current.ClipKeepMinutes = (int)Math.Clamp(days * 24L * 60, 0, int.MaxValue);
            Current.ClipKeepDays = null;
        }
        Current.MoveApiFileTools();
        // Some files kept the old usage default even after the user chose a shared gauge.
        if (Current.UsageShape == "ruler")
        {
            Current.UsageShape = "gauge";
            Current.gaugeShape ??= "ruler";
        }
        // 0.9.2 saved its default of 5 idle minutes: a restarted Claude CLI rewrites its whole prompt cache, so 0.9.3 is
        // back at 10 (the starts after 0.9.2 until 바뀐 점 opens, when SeenVersion moves on)
        if (Current.SeenVersion == "0.9.2" && Current.AiIdleMinutes == 5) Current.AiIdleMinutes = 10;
        Lang.Init(Current.Language);
        // before Claude and ChatGPT had a model each, "chatgpt" was one of the models
        if (Current.AiModel.StartsWith("chatgpt", StringComparison.Ordinal))
        {
            Current.AiProvider = "chatgpt";
            Current.AiModel = Ai.ClaudeModel.Default;
        }
        saver = Saver.ForJson(Paths.In("settings.json"), () => Current);
    }

    /// The API chats' file and command tools had one switch before each action had its 권한: off is the four of them
    /// 사용 안 함 (read once; the switch is gone after).
    internal void MoveApiFileTools()
    {
        if (ApiFileTools is not { } files) return;
        if (!files)
            foreach (string action in ToolPermissions.FileActions) Permissions[action] = ToolPermissions.Off;
        ApiFileTools = null;
    }

    /// Settings from before TutorialSeen: an onboarded user has seen the pages that existed then.
    internal void MoveOnboarded(bool existed)
    {
        Onboarded ??= existed;
        if (Onboarded == true && TutorialSeen is null) TutorialSeen = [.. TutorialSteps.Before];
    }

    /// The tutorial closed (finished, skipped or closed): every page counts as seen, also one this PC did not show.
    internal void MarkTutorialSeen()
    {
        Onboarded = true;
        TutorialSeen = TutorialSteps.AllSeen(TutorialSeen);
    }

    private static int version;

    /// How many times the settings were saved this run: a cache built from them (Ui\Settings\SettingsCatalog.cs) is
    /// built again once it moves.
    public static int Version => Volatile.Read(ref version);

    /// A save was asked for (any thread): what follows a setting checks it again (AiUsage's timer).
    public static event Action? Saved;

    public static void Save()
    {
        Interlocked.Increment(ref version);
        saver?.Touch();
        Saved?.Invoke();
    }

    public static void Flush() => saver?.Flush();

    /// Where windows were left, the home left for another, what the player is at, which version's notes opened, whether the
    /// Everything card showed and the order 컬러 팔레트 was left in: saved often (a drag, a volume step) or once, and on no
    /// settings line. Not the launcher's size: 런처 창 크기 shows it.
    private static readonly string[] Unshown =
    [
        nameof(PreviousHome), nameof(HomeRoom), nameof(HomeWide), nameof(HomeSplit), nameof(HomeSplit3), nameof(BoardChatWidth), nameof(BoardSideFolded), nameof(DocSize), nameof(ChatMaximized), nameof(ChatBounds), nameof(NoticeX), nameof(NoticeY), nameof(Tools),
        nameof(PlayerVolume), nameof(PlayerShuffle), nameof(PlayerRepeat), nameof(SeenVersion), nameof(EverythingCardShown), nameof(PaletteOrder),
    ];

    /// What Ctrl+Z in the settings leaves alone (Ui\Settings\SettingsHistory.cs), as it reaches past the settings: a
    /// restart, Windows' start-up entry, a prompt for the administrator, files other programs read, the add-ons' programs,
    /// the accounts signed in with, the launcher's window; and the home, which is kept by itself (HomeBook).
    private static readonly string[] Outside =
    [
        nameof(Language), nameof(Autostart), nameof(WinKeyAdmin), nameof(ExportUsage), nameof(NoticeApprove), nameof(AddonsOn), nameof(AddonsConfirmed),
        nameof(ClaudeChatAccount), nameof(GptChatAccount), nameof(Width), nameof(Height), nameof(Home),
    ];

    /// The settings as written, without Unshown.
    private static readonly JsonSerializerOptions CatalogOptions = Without(Unshown);

    private static readonly JsonSerializerOptions HistoryOptions = Without([.. Unshown, .. Outside]);

    private static JsonSerializerOptions Without(string[] names) => new(Json.Options)
    {
        WriteIndented = false,
        TypeInfoResolver = StoreTypes.Resolver.WithAddedModifier(info =>
        {
            if (info.Type != typeof(Settings)) return;
            // These names differ only in case on disk. Asking for AttributeProvider would reflect every property.
            foreach (var p in info.Properties)
                if (names.Contains(p.Name, StringComparer.OrdinalIgnoreCase)) p.ShouldSerialize = static (_, _) => false;
        }),
    };

    /// The settings as they are now, but for Unshown and Outside: a copy, by the names they are written with.
    internal static JsonObject Written() => (JsonObject)JsonSerializer.SerializeToNode(Current, HistoryOptions)!;

    /// The accounts' name as written. Other parts hold the accounts themselves, so a list read anew must not take their place.
    private const string AccountsKey = "aiAccounts";

    /// The settings `keys` as `was` (Written) has them. What follows a setting is the caller's to call.
    internal static void Restore(JsonObject was, IReadOnlySet<string> keys)
    {
        if (keys.Count == 0) return;
        var old = was.Deserialize<Settings>(Json.Options)!;
        foreach (var p in Json.Options.GetTypeInfo(typeof(Settings)).Properties)
            if (p is { Get: { } get, Set: { } set } && p.Name != AccountsKey && keys.Contains(p.Name)) set(Current, get(old));
    }

    private static (int version, byte[] print)? printed;

    /// What the settings pages read, as bytes (the settings as written, without Unshown): a cache of the
    /// pages' lines (Ui\Settings\SettingsCatalog.cs) is built again when these move, not at each save. Worked out again
    /// only once Version has moved. The UI thread's (where the settings change).
    public static byte[] CatalogFingerprint()
    {
        int v = Version;
        if (printed is { } p && p.version == v) return p.print;
        byte[] print = JsonSerializer.SerializeToUtf8Bytes(Current, CatalogOptions);
        printed = (v, print);
        return print;
    }

    /// 설정 > 데이터 > 설정 기본값으로: default settings that keep what is the user's data rather than a choice (the added
    /// accounts and the ones the chats use, item shortcuts, omp's model list, whether the Win-key helper is installed)
    /// and where the first run, the release notes and the Everything card stand.
    internal Settings Kept() => new()
    {
        AiAccounts = AiAccounts,
        ClaudeChatAccount = ClaudeChatAccount,
        GptChatAccount = GptChatAccount,
        ItemKeys = ItemKeys,
        OmpModels = OmpModels,
        WinKeyAdmin = WinKeyAdmin,
        Onboarded = Onboarded,
        TutorialSeen = TutorialSeen,
        SeenVersion = SeenVersion,
        EverythingCardShown = EverythingCardShown,
    };

    /// Kept written over settings.json for the restart that follows, and this run's saving stopped so nothing in memory
    /// goes back over it. A file that did not read at start is read again first: it holds the accounts Kept keeps, which
    /// this run's defaults don't. False when the file still can't be read or the write failed (saving is then stopped:
    /// KeepCurrent starts it again).
    public static bool WriteDefaults()
    {
        string file = Paths.In("settings.json");
        if (Json.IsBlocked(file))
        {
            var restored = Json.Load<Settings>(file);
            if (Json.IsBlocked(file)) return false;
            Current = restored; // KeepCurrent also needs these accounts if the restart fails
        }
        saver?.Dispose();
        saver = null;
        return Json.Save(file, Current.Kept());
    }

    /// The restart after WriteDefaults did not start: what is in memory goes back to the file and saving goes on.
    public static void KeepCurrent()
    {
        Json.Save(Paths.In("settings.json"), Current);
        saver ??= Saver.ForJson(Paths.In("settings.json"), () => Current);
    }
}
