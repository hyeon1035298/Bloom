using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.App;

/// Bloom Lens: picking an area of the screen and what is done with it.
internal sealed partial class Host
{
    /// The reading language from the settings (null = the automatic one, Ocr.Automatic).
    public string? OcrLanguage() => Settings.Current.OcrLanguage is { Length: > 0 } l && l != "auto" ? l : null;

    /// Screen text: pick an area, then read it (text), translate it once (translate) or keep
    /// translating it (live). Reading stays on the PC (Ocr.Recognize); only translating calls Claude / ChatGPT.
    /// The area picked last (Bloom Lens): where it is, its pixels, its PNG (for the preview and the AI).
    public LensShot? LastLens { get; private set; }

    /// Bloom Lens: pick an area, then "menu" shows what to do with it; ask / text / translate / live do that at once.
    public async void StartLens(string kind)
    {
        if (kind == "record" && IsRecording)
        {
            StopRecording(); // the shortcut or the command again: stop
            return;
        }
        if (ocrBusy) return;
        ocrBusy = true;
        try
        {
            EcoMode.Off();
            Window.Dismiss();
            await Task.Delay(150); // the launcher is off the screen before the picture is taken
            string hint = kind switch
            {
                "ask" => Tr("AI에게 보여 줄 영역을 드래그해 선택하세요", "Drag to select an area to show AI"),
                "live" => Tr("실시간으로 번역할 영역을 드래그해 선택하세요", "Drag to select an area for live translation"),
                "translate" => Tr("번역할 영역을 드래그해 선택하세요", "Drag to select an area to translate"),
                "text" => Tr("글자를 읽을 영역을 드래그해 선택하세요", "Drag to select an area to recognize text"),
                "pin" => Tr("화면에 고정할 영역을 드래그해 선택하세요", "Drag to select an area to pin to screen"),
                "capture" => Tr("캡처할 영역을 드래그해 선택하세요", "Drag to select an area to capture"),
                "record" => Tr("녹화할 영역을 드래그해 선택하세요", "Drag to select an area to record"),
                "palette" => Tr("팔레트를 만들 영역을 드래그해 선택하세요", "Drag to select an area to create a color palette"),
                _ => Tr("영역을 드래그해 선택하세요 — 선택한 뒤 작업을 고를 수 있습니다", "Drag to select an area — then choose an action"),
            };
            var pick = await Ocr.ScreenGrab.Pick(hint, kind == "capture"); // 화면 캡처 draws on the area before it goes anywhere
            if (pick is not { } p) return;
            if ((p.then ?? kind) == "record")
            {
                Record(p.rect); // 화면 녹화, or 녹화 on the capture's drawing bar: the live screen, not this picture
                return;
            }
            var shot = new LensShot(p.rect, p.bgra, SaveLens(p.rect, p.bgra), DateTime.Now);
            LastLens = shot;
            kind = p.then ?? kind;
            if (kind == "menu")
            {
                OpenView(Mode.Lens);
                _ = ReleaseLensPixelsLater(shot);
                return;
            }
            await LensDo(kind);
        }
        catch (Exception e)
        {
            Log.Error("lens", e);
        }
        finally
        {
            ocrBusy = false;
        }
    }

    /// One of the nine things to do with the last area (and 저장 and 다른 이름으로 저장, from the capture's drawing bar).
    public async Task LensDo(string kind)
    {
        if (LastLens is not { } l) return;
        try
        {
            switch (kind)
            {
                case "ask":
                    if (!Window.IsShowing) SummonInto(Mode.Chat);
                    Window.ShowChat(Chats.New(), null, null, l.Png);
                    return;
                case "live":
                    Window.Dismiss();
                    new Ocr.TranslateWindow(this, l.Rect, null, true).Show();
                    return;
                case "pin":
                    Window.Dismiss();
                    new Ocr.PinWindow(this, l).Show();
                    return;
                case "capture":
                    Window.Dismiss(); // back to the app it is pasted into
                    await Capture(l);
                    return;
                case "record":
                    Window.Dismiss();
                    Record(l.Rect);
                    return;
                case "save":
                    Window.Dismiss();
                    await SaveCapture(l, Picture(l), null);
                    return;
                case "saveas":
                    Window.Dismiss();
                    SavePicture(l, Picture(l), null);
                    return;
                case "palette":
                    await MakePalette(l);
                    return;
                case "google":
                    Window.Dismiss();
                    await SearchImage(l);
                    return;
            }
            if (kind == "translate" && Ocr.TranslateWindow.LensWay)
            {
                // Google Lens reads the picture itself: no reading here first
                Window.Dismiss();
                new Ocr.TranslateWindow(this, l.Rect, null, false, picture: l.Pixels()).Show();
                return;
            }
            var (px, w, h, _) = Ocr.ScreenGrab.ForOcr(l.Pixels(), l.Rect.Width, l.Rect.Height);
            var r = await Ocr.Ocr.Recognize(px, w, h, OcrLanguage());
            if (r is null || r.Text.Trim().Length == 0)
            {
                Summon();
                if (r is null)
                    Notices.Result(false, "Bloom Lens", Tr("글자 인식 실패", "Text Recognition Failed"), Tr("OCR 엔진과 인식 언어를 확인하세요", "Check the OCR engine and the recognition language"), Tr("OCR 설정", "OCR Settings"), () => OpenSettings("tools", Tr("인식 언어", "Recognition language")));
                else Window.ShowToast(Tr("인식된 글자 없음", "No text recognized"));
                return;
            }
            if (kind == "translate")
            {
                Window.Dismiss();
                // with the area's pixels and the reading's lines: the translation can lie over the text (제자리 번역)
                new Ocr.TranslateWindow(this, l.Rect, r.Text, false, new Ocr.OcrReading(r, l.Pixels(), (double)w / l.Rect.Width)).Show();
                return;
            }
            LastOcr = r;
            if (Settings.Current.OcrCopy) Launch.Copy(r.Text);
            OpenView(Mode.Ocr);
            Window.ShowToast(Settings.Current.OcrCopy ? Tr($"{r.Lines.Count}줄 인식·복사 완료", $"Recognized and copied {r.Lines.Count} line(s)") : Tr($"{r.Lines.Count}줄 인식 완료", $"Recognized {r.Lines.Count} line(s)"));
        }
        catch (Exception e)
        {
            Log.Error("lens " + kind, e);
        }
        finally
        {
            ReleaseLensPixels(l);
        }
    }

    /// How long the pixels of an area waiting in the Lens view (nothing picked yet) are kept before they go.
    private static readonly TimeSpan LensPixelsKept = TimeSpan.FromMinutes(5);

    /// The last area's pixels go once an action is done with them: LensShot.Pixels reads them back from its PNG when
    /// another action wants them (tens of ms). Kept while there is no PNG to read them from.
    private void ReleaseLensPixels(LensShot l)
    {
        if (ReferenceEquals(LastLens, l) && l.Bgra.Length > 0 && File.Exists(l.Png)) LastLens = l with { Bgra = [] };
    }

    private async Task ReleaseLensPixelsLater(LensShot l)
    {
        await Task.Delay(LensPixelsKept);
        ReleaseLensPixels(l);
    }

    /// The pixels of a Lens copy whose pixels went (ReleaseLensPixels), decoded from its PNG; blank when that copy was
    /// deleted since (설정 › 캡처 저장본 모두 삭제) or doesn't read, so an action finds nothing rather than fails.
    internal static byte[] ReadLensPixels(LensShot l)
    {
        int w = l.Rect.Width, h = l.Rect.Height;
        var px = new byte[w * h * 4];
        try
        {
            using var fs = File.OpenRead(l.Png);
            var frame = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.None).Frames[0];
            if (frame.PixelWidth == w && frame.PixelHeight == h) new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0).CopyPixels(px, w * 4, 0);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException)
        {
            Log.Error("lens pixels", e);
        }
        return px;
    }

    /// 캡처: the area as a picture on the clipboard (the bitmap + its PNG) and in the captures' folder (Screenshots, like
    /// Windows' Snipping Tool, unless 캡처 바로 저장 has another), told by a corner card.
    private static async Task Capture(LensShot l)
    {
        var picture = Picture(l);
        bool ok = Launch.CopyImage(picture, l.Png);
        string? saved = await SaveToFolder(l, picture);
        var (w, h) = (l.Rect.Width, l.Rect.Height);
        string detail = !ok ? Tr("다른 앱에서 클립보드를 사용 중입니다 — 다시 시도하세요", "Another app is using the clipboard — please try again")
            : saved is null ? Tr($"{w} × {h} · Ctrl+V로 붙여넣으세요", $"{w} × {h} · Press Ctrl+V to paste")
            : Path.GetDirectoryName(saved) is { } dir && dir != Paths.Screenshots ? Tr($"{w} × {h} · Ctrl+V로 붙여넣으세요 · {FolderName(dir)} 폴더에 저장됨", $"{w} × {h} · Press Ctrl+V to paste · Saved to {FolderName(dir)}")
            : Tr($"{w} × {h} · Ctrl+V로 붙여넣으세요 · 스크린샷 폴더에 저장됨", $"{w} × {h} · Press Ctrl+V to paste · Saved to Screenshots folder");
        Notices.Result(ok, "Bloom Lens", ok ? Tr("캡처 복사 완료", "Capture Copied") : Tr("클립보드에 복사하지 못했습니다. 다시 시도하세요.", "Could not copy to clipboard. Please try again."), detail);
    }

    /// A folder's own name; a drive's root has none and shows as it is ("D:\").
    private static string FolderName(string dir) => Path.GetFileName(dir.TrimEnd('\\')) is { Length: > 0 } name ? name : dir;

    /// 구글 이미지 검색: Google Lens' results for the area, in the browser links open in, which sends the picture itself
    /// (the page ImageSearch writes; it goes after ImageSearch.PageKept). When the page can't be written or no browser
    /// starts, the picture goes on the clipboard and the Lens page opens, so pasting it there still works (the notice says
    /// when the clipboard was busy instead).
    private static async Task SearchImage(LensShot l)
    {
        string lang = Lang.Code;
        string? page = await Task.Run(() => Browser.ImageSearch.WritePage(l.Png, LensDir, lang));
        if (page is not null)
        {
            if (await Browser.Web.OpenPage(page))
            {
                _ = Browser.ImageSearch.RemoveLater(page);
                return;
            }
            Browser.ImageSearch.Remove(page);
        }
        bool copied = Launch.CopyImage(Picture(l), l.Png);
        Browser.Web.Open(Browser.ImageSearch.LensPage);
        Notices.Result(false, "Bloom Lens", Tr("Google로 이미지를 보내지 못했습니다", "Could not send the image to Google"),
            copied ? Tr("열린 Google 렌즈 페이지에 Ctrl+V로 붙여넣으세요", "Press Ctrl+V on the Google Lens page that opened") : Tr("다른 앱에서 클립보드를 사용 중입니다 — 다시 시도하세요", "Another app is using the clipboard — please try again"));
    }

    /// The capture written into the captures' folder (CaptureFolder): its file, or null when it can't be written there.
    /// Never pruned: the folder is the user's. Off this thread: a picked folder can be on a drive that wakes up first.
    private static async Task<string?> SaveToFolder(LensShot l, BitmapSource picture)
    {
        string dir = CaptureFolder.Current;
        byte[]? png = File.Exists(l.Png) ? null : Encode(picture); // the Lens copy is a PNG already: no second encode
        return await Task.Run(() =>
        {
            try
            {
                Directory.CreateDirectory(dir);
                string file = CaptureFolder.FreeFile(dir, l.At);
                if (png is null) File.Copy(l.Png, file);
                else File.WriteAllBytes(file, png);
                return file;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                Log.Error("screenshot save", e);
                return null;
            }
        });
    }

    private static byte[] Encode(BitmapSource picture)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(picture));
        using var bytes = new MemoryStream();
        enc.Save(bytes);
        return bytes.ToArray();
    }

    /// 저장 (the capture's drawing bar, a pinned picture): into the captures' folder at once while 캡처 바로 저장 is on, with a
    /// card that says where; else the file dialog.
    public async Task SaveCapture(LensShot l, BitmapSource picture, System.Windows.Window? owner)
    {
        if (!Settings.Current.CaptureQuickSave)
        {
            SavePicture(l, picture, owner);
            return;
        }
        if (await SaveToFolder(l, picture) is not { } file)
        {
            Notices.Result(false, "Bloom Lens", Tr("캡처를 저장하지 못했습니다", "Could not save the capture"), Tr("설정에서 캡처 저장 폴더를 확인하세요", "Check the capture folder in Settings"),
                Tr("설정 열기", "Open Settings"), () => OpenSettings("tools", Tr("캡처 저장 폴더", "Capture folder")));
            return;
        }
        Notices.Done("Bloom Lens", Tr("캡처 저장 완료", "Capture Saved"), $"{l.Rect.Width} × {l.Rect.Height} · {FolderName(Path.GetDirectoryName(file)!)}",
            new (string, Action)[]
            {
                (Tr("열기", "Open"), () => Launch.Open(file)),
                (Tr("폴더에서 보기", "Show in folder"), () => Launch.Reveal(file)),
            });
    }

    private static BitmapSource Picture(LensShot l)
    {
        var picture = BitmapSource.Create(l.Rect.Width, l.Rect.Height, 96, 96, PixelFormats.Bgra32, null, l.Pixels(), l.Rect.Width * 4);
        picture.Freeze();
        return picture;
    }

    /// 저장…: the picture to a file the user names (Pictures first) — its Lens copy, or written from the pixels when
    /// 설정 › 캡처 저장본 모두 삭제 took that copy away.
    public static void SavePicture(LensShot l, BitmapSource picture, System.Windows.Window? owner)
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            FileName = CaptureFolder.FileName(l.At),
            Filter = "PNG|*.png",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
        };
        if ((owner is null ? dlg.ShowDialog() : dlg.ShowDialog(owner)) != true) return;
        try
        {
            if (File.Exists(l.Png)) File.Copy(l.Png, dlg.FileName, true); // already a PNG: no second encode
            else File.WriteAllBytes(dlg.FileName, Encode(picture));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("lens save", e);
        }
    }

    /// The picked area as a PNG under Local\lens (the last 30 are kept; a chat that sent one shows it).
    public void SetLensForQa(Ocr.ScreenRect rect, byte[] bgra) => LastLens = new LensShot(rect, bgra, SaveLens(rect, bgra), DateTime.Now);

    /// How many of the newest Lens copies stay.
    public const int LensKeep = 30;

    /// Where the Lens copies are kept (설정 › Bloom Lens › 캡처 저장본).
    public static string LensDir => Paths.InLocal("lens");

    /// How many Lens copies there are and their size on disk.
    public static (int count, long bytes) LensFiles()
    {
        var dir = new DirectoryInfo(LensDir);
        if (!dir.Exists) return (0, 0);
        var files = dir.GetFiles("*.png");
        return (files.Length, files.Sum(f => f.Length));
    }

    /// 캡처 저장본 지우기: every Lens copy. Pinned pictures keep showing (they hold their own pixels); a chat that sent
    /// one shows no preview of it any more. Returns how many went.
    public int ClearLensFiles()
    {
        var dir = new DirectoryInfo(LensDir);
        if (!dir.Exists) return 0;
        int n = 0;
        foreach (var f in dir.GetFiles("*.png"))
            try
            {
                f.Delete();
                n++;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Log.Error("lens clear", e);
            }
        Browser.ImageSearch.Sweep(LensDir, TimeSpan.Zero); // a Google search page still waiting to go holds a copy too
        LastLens = null; // its file is gone; the Lens menu needs a new area
        return n;
    }

    /// The area's Lens copy written, and its path. When it can't be written (a full disk, a folder it may not write to)
    /// the action goes on without it: the path is then of no file, as after 캡처 저장본 모두 삭제, and the shot keeps its
    /// pixels (ReleaseLensPixels).
    private static string SaveLens(Ocr.ScreenRect rect, byte[] bgra)
    {
        string dir = LensDir;
        string file = Path.Combine(dir, DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".png");
        bool written = false;
        try
        {
            Directory.CreateDirectory(dir);
            var bmp = BitmapSource.Create(rect.Width, rect.Height, 96, 96, PixelFormats.Bgra32, null, bgra, rect.Width * 4);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using (var fs = File.Create(file)) enc.Save(fs);
            written = true;
            foreach (var old in new DirectoryInfo(dir).GetFiles("*.png").OrderByDescending(f => f.Name).Skip(LensKeep))
                try
                {
                    old.Delete();
                }
                catch (IOException)
                {
                }
        }
        // InvalidOperationException: what the PNG encoder throws when a write to its stream fails part way
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Log.Error("lens copy", e);
            // a copy cut short (the disk filled as it was written) is no copy: left there it would pass for the picture,
            // and the shot's pixels would be let go for it
            if (!written)
                try
                {
                    File.Delete(file);
                }
                catch (Exception left) when (left is IOException or UnauthorizedAccessException)
                {
                }
        }
        return file;
    }

    private Space.SpaceWindow? spaceWindow;
}
