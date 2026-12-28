using System;

namespace Bloom.App;

internal sealed class Options
{
    public string? Data;
    public bool NoHook, NoTray, Settings, Show;
    public bool Autostart; // --autostart: started at sign-in (the Run entry, the logon task): add-ons first, and a second start stays quiet
    public string? SettingsPage; // --settings-page <key>: 설정 on that page (SettingsHandoff); implies Settings
    public bool Tour; // --tour: the whole tutorial at this start (a restart for a language picked in it)
    public string? Open; // --open <file>: a Markdown file to open in its document window (Explorer's 연결 프로그램)
    public string? BoardLink; // bloom://board/join?… (or --open <share link>): the shared board to open (BoardLinkHandoff)
    public bool Demo; // --demo: the recording mode (Core.Demo), on a --data folder only
    public double? QaScale; // --qa-scale <n>: QA pictures at n× (README and promo pictures want 2)
    public string? NotesFrom; // --notes-from <address>: 바뀐 점's files from there instead of GitHub (with --data: QA before a push)
    public int? Display;
    public string? CaptureDir;
    public string? GlassFile;
    public string? ChromeDir; // --qa-chrome <dir>: the settings and AI chat windows' captions on a monitor (Captures.Chrome)
    public string? ChatFile;
    public string? WarmFile; // --qa-warm: time to the first text of an answer, cold vs pre-started (WarmBench)
    public string? QaModel, QaEffort, QaAsk;
    public string? QaSet; // --capture: "new" = only the newest screens
    public string? PasteFile; // --qa-paste: paste into a test window of our own
    public string? OcrFile; // --qa-ocr: read a drawn picture back
    public string? LiveDir; public int[]? LiveRect; // --qa-live <x,y,w,h> <dir>: 실시간 번역 over that area of the screen (Captures.LiveTranslate)
    public int LiveSeconds = 40; // --qa-live-seconds <n>
    public string? PickDir; // --qa-pick <dir>: the colour picker on the real monitors, its tip moved by the run (Captures.PickLive)
    public bool QaTranslate; // --qa-translate: and translate one line with each engine
    public string[]? OcrSheet; // --qa-ocr <out.txt> --qa-ocr-sheet <png> <truth.json>: both OCR engines on a sample sheet instead (Captures.OcrBench)
    public string? SpaceDir, SpacePath; // --qa-space <dir> --qa-space-path <folder>
    public string[]? LensQa; // --qa-lens <dir> <png>…: each picture translated by Google Lens and by the AI for real (Captures.LensQa)
    public string? Lang; // --lang ko|en: this run's language whatever the settings say (dev, QA)
    public int? MeasureSeconds; // --qa-measure <s>: run as usual (notice cards off-screen, no sounds), write memory.txt, quit
    public int? SummonRounds; // --qa-summon <n>: n cold + warm openings timed (SummonBench), summon.txt, quit
    public int? ResponsiveRounds; // --qa-responsive <n>: isolated synthetic search/render/dispatcher measurement, then quit
    public string? MdBenchFile, MdBenchIn; // --qa-md <out.txt> [--qa-md-in "label=path|…"]: the Markdown view timed (MdBench)
    public int MdBenchRounds = 5; // --qa-md-rounds <n>
    public bool AfterUnattended; // --unattended: started by an unattended run (Host.StartSuccessor) to reset or restart it

    /// Without a separate data folder even a short probe or its successor would use the installed profile.
    public bool MissingData => string.IsNullOrWhiteSpace(Data) && (Data is not null || Demo || Unattended);

    /// A run with no one in front of it: QA pictures (`--capture`, with `--demo` too), every `--qa-*` run and bench, and
    /// the Bloom one of them starts to reset or restart it (`--unattended`). Nothing of it is activated or takes the
    /// foreground (Native.Unattended). `--demo` alone is recorded by a person.
    public bool Unattended => CaptureDir is not null || GlassFile is not null || ChromeDir is not null || ChatFile is not null || WarmFile is not null
        || PasteFile is not null || OcrFile is not null || LiveDir is not null || PickDir is not null || SpaceDir is not null || MeasureSeconds is not null || SummonRounds is not null
        || ResponsiveRounds is not null || MdBenchFile is not null || LensQa is not null || AfterUnattended;
}

/// Owns the services and the window and carries out commands.
/// One Bloom Lens pick: the screen area, its pixels (BGRA, physical size) and the PNG saved of it. Bgra is empty once
/// Host let the pixels go after an action (a full screen is 14 MB); Pixels() then reads them back from the PNG.
internal sealed record LensShot(Ocr.ScreenRect Rect, byte[] Bgra, string Png, DateTime At)
{
    public bool Covered { get; init; }

    public byte[] Pixels() => Bgra.Length > 0 ? Bgra : Host.ReadLensPixels(this);
}
