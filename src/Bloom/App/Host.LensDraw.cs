using System;
using System.Threading.Tasks;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.App;

/// What follows a pick on the screen, and a capture taken up again to be drawn on.
internal sealed partial class Host
{
    /// The launcher is off the screen this long after it is told to go, so it is in no picture.
    private const int LauncherGone = 150;

    /// The hint of a pick for `kind`: a window can be clicked, any area dragged.
    internal static string LensHint(string kind) => kind switch
    {
        "capture" => Tr("캡처할 창을 클릭하거나 영역을 드래그하세요", "Click a window or drag an area to capture"),
        "ask" => Tr("AI에게 보여 줄 창을 클릭하거나 영역을 드래그하세요", "Click a window or drag an area to show AI"),
        "live" => Tr("실시간으로 번역할 창을 클릭하거나 영역을 드래그하세요", "Click a window or drag an area for live translation"),
        "translate" => Tr("번역할 창을 클릭하거나 영역을 드래그하세요", "Click a window or drag an area to translate"),
        "text" => Tr("글자를 읽을 창을 클릭하거나 영역을 드래그하세요", "Click a window or drag an area to recognize text"),
        "pin" => Tr("화면에 고정할 창을 클릭하거나 영역을 드래그하세요", "Click a window or drag an area to pin to screen"),
        "record" => Tr("녹화할 창을 클릭하거나 영역을 드래그하세요", "Click a window or drag an area to record"),
        "palette" => Tr("팔레트를 만들 창을 클릭하거나 영역을 드래그하세요", "Click a window or drag an area to create a color palette"),
        _ => Tr("창을 클릭하거나 영역을 드래그하세요. 선택한 뒤 작업을 고를 수 있습니다", "Click a window or drag an area, then choose an action"),
    };

    /// A capture drawn on again where it was taken from (ScreenGrab.DrawOn): what the bar then chooses is done with the
    /// drawn-on picture, as after a pick.
    public async void DrawOn(LensShot l)
    {
        if (ocrBusy) return;
        ocrBusy = true;
        try
        {
            EcoMode.Off();
            Window.Dismiss();
            var gone = Task.Delay(LauncherGone);
            byte[] pixels = await Task.Run(l.Pixels); // from its file when they went meanwhile
            await gone;
            await AfterPick(await Ocr.ScreenGrab.DrawOn(l.Rect, pixels, l.Covered), "capture");
        }
        catch (Exception e)
        {
            Log.Error("lens draw", e);
        }
        finally
        {
            ocrBusy = false;
        }
    }

    /// The picked area kept as the last one, and `kind`, or what the capture's bar chose, done with it. Nothing for a pick
    /// that was given up.
    private async Task AfterPick(Ocr.PickedArea? pick, string kind)
    {
        if (pick is not { } p) return;
        kind = p.Then ?? kind;
        if (kind == "record")
        {
            if (!p.Covered) Record(p.Rect); // the live screen cannot carry the picture's covers
            return;
        }
        var shot = KeepPick(p);
        if (kind == "menu")
        {
            OpenView(Mode.Lens);
            _ = ReleaseLensPixelsLater(shot);
            return;
        }
        await LensDo(kind);
    }

    /// All actions use one picture, both in memory and when read back from the Lens folder.
    internal LensShot KeepPick(Ocr.PickedArea pick) =>
        LastLens = new LensShot(pick.Rect, pick.Bgra, SaveLens(pick.Rect, pick.Bgra), DateTime.Now) { Covered = pick.Covered };
}
