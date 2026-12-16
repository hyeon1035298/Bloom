using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.App;
using Bloom.Core;
using Bloom.Native;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.Ocr;

/// Bloom Lens › 화면에 고정: the picked area stays on top of everything, right where it was taken, as a picture to look at
/// while working (a reference, a number to copy, a bit of a chat). Drag moves it, the wheel sizes it (Ctrl+wheel: see
/// through), 0 takes it back to its size, a double click or Esc closes it; the right button has copy, save and read text.
internal sealed class PinWindow : Window
{
    private readonly Host host;
    private readonly ScreenRect area; // where it was taken (physical pixels)
    private readonly LensShot shot; // its Lens copy on disk (Local\lens) is what 복사 and 저장 hand on
    private readonly WriteableBitmap picture; // the only copy of the pixels this window keeps
    private readonly PopupMenu menu = new();
    private double scale = 1;
    private bool placing; // the first Place is moving the pin onto the area: a change of scale on the way is its own

    public PinWindow(Host host, LensShot shot)
    {
        this.host = host;
        area = shot.Rect;
        this.shot = shot with { Bgra = [] }; // the pixels live in `picture` only
        // WPF's own copy, written once and never frozen (ScreenGrab.DesktopPicture says why): Pbgra32 is the same bytes
        // for opaque screen pixels and is drawn as it is, where Bgra32 kept a converted copy of the picture beside it
        picture = new WriteableBitmap(shot.Rect.Width, shot.Rect.Height, 96, 96, PixelFormats.Pbgra32, null);
        picture.WritePixels(new Int32Rect(0, 0, shot.Rect.Width, shot.Rect.Height), shot.Pixels(), shot.Rect.Width * 4, 0);
        Title = Tr("Bloom 화면 고정", "Bloom Screen Pin");
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true; // Ctrl+wheel fades it
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        Background = Brushes.Transparent;
        WindowStartupLocation = WindowStartupLocation.Manual;
        UseLayoutRounding = true;
        var image = new Image { Source = picture, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        Content = new Border
        {
            BorderBrush = Theme.P.Accent,
            BorderThickness = new Thickness(1),
            Child = image,
            ToolTip = Tr("끌어서 옮기기 · 휠 크기 · Ctrl+휠 투명도 · 0 원래 크기 · 더블클릭 · Esc 닫기 · 오른쪽 클릭 메뉴",
                "Drag to move · Wheel to resize · Ctrl+Wheel opacity · 0 original size · Double-click · Esc to close · Right-click menu"),
        };
        SourceInitialized += (_, _) =>
        {
            Glass.ToolWindow(this);
            placing = true;
            Place(area.X, area.Y);
            placing = false;
        };
        // brought onto the area's monitor from one of another scale, WPF resizes the pin by the ratio: back to the area's
        // size, once (dragged to another monitor later, it keeps its size in DIPs as WPF sizes it, and a put-back done
        // once can't go back and forth between two monitors)
        DpiChanged += (_, _) =>
        {
            if (!placing) return;
            placing = false;
            Dispatcher.BeginInvoke(() => Place(area.X, area.Y));
        };
        // the closed window's last frame goes first, then the picture's native buffers now rather than at some GC
        Closed += (_, _) =>
        {
            image.Source = null;
            Dispatcher.BeginInvoke(() => ScreenGrab.LetGo(picture), System.Windows.Threading.DispatcherPriority.ContextIdle);
        };
        MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount == 2) Close();
            else DragMove();
        };
        MouseRightButtonUp += (_, e) =>
        {
            menu.Open(Actions());
            e.Handled = true;
        };
        MouseWheel += (_, e) =>
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) Opacity = Math.Clamp(Opacity + (e.Delta > 0 ? 0.1 : -0.1), 0.2, 1);
            else Resize(scale * (e.Delta > 0 ? 1.1 : 1 / 1.1));
        };
        KeyDown += (_, e) =>
        {
            if (menu.HandleKey(e.Key))
            {
                e.Handled = true;
                return;
            }
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            switch (e.Key)
            {
                case Key.Escape:
                    Close();
                    break;
                case Key.D0 or Key.NumPad0:
                    Resize(1);
                    Opacity = 1;
                    break;
                case Key.C when ctrl:
                    Copy();
                    break;
                case Key.S when ctrl:
                    if (e.IsRepeat) break; // held down, a save without a dialog would write file after file
                    if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) SaveAs();
                    else Save();
                    break;
                default:
                    return;
            }
            e.Handled = true;
        };
    }

    private List<ActionItem> Actions()
    {
        var items = new List<ActionItem> { new() { Title = Tr("그림 복사", "Copy Image"), Keys = "Ctrl+C", Glyph = G.Copy, Run = Copy } };
        if (Settings.Current.CaptureQuickSave)
        {
            items.Add(new() { Title = Tr("바로 저장", "Save Now"), Keys = "Ctrl+S", Glyph = G.Save, Run = Save });
            items.Add(new() { Title = Tr("다른 이름으로 저장…", "Save As…"), Keys = "Ctrl+Shift+S", Glyph = G.SaveAs, Run = SaveAs });
        }
        else items.Add(new() { Title = Tr("그림 저장…", "Save Image…"), Keys = "Ctrl+S", Glyph = G.Document, Run = Save });
        items.Add(new() { Title = Tr("글자 읽어 복사", "Recognize & Copy Text"), Glyph = G.Page, Run = ReadText });
        items.Add(new() { Title = Tr("원래 크기로", "Restore Size"), Keys = "0", Glyph = G.Refresh, Run = () => { Resize(1); Opacity = 1; } });
        items.Add(new() { Title = "" });
        items.Add(new() { Title = Tr("닫기", "Close"), Keys = "Esc", Glyph = G.Close, Run = Close });
        return items;
    }

    /// The size at `s` × the picked area (physical pixels), the top-left corner staying put.
    private void Resize(double s)
    {
        scale = Math.Clamp(s, 0.2, 4);
        if (Win32.GetWindowRect(new WindowInteropHelper(this).Handle, out var r)) Place(r.Left, r.Top);
    }

    private void Place(int x, int y)
    {
        IntPtr h = new WindowInteropHelper(this).Handle;
        Win32.SetWindowPos(h, Win32.HWND_TOPMOST, x, y, Math.Max(8, (int)Math.Round(area.Width * scale)), Math.Max(8, (int)Math.Round(area.Height * scale)), Win32.SWP_NOACTIVATE);
    }

    private void Copy() => Launch.CopyImage(picture, shot.Png);

    private void Save() => _ = host.SaveCapture(shot, picture, this);

    private void SaveAs() => Host.SavePicture(shot, picture, this);

    private async void ReadText()
    {
        var bgra = new byte[area.Width * area.Height * 4];
        picture.CopyPixels(bgra, area.Width * 4, 0);
        var (px, w, h, _) = ScreenGrab.ForOcr(bgra, area.Width, area.Height);
        var r = await Ocr.Recognize(px, w, h, host.OcrLanguage());
        if (r is null || r.Text.Trim().Length == 0)
        {
            Notices.Result(false, "Bloom Lens", Tr("인식된 글자 없음", "No text recognized"), null);
            return;
        }
        Launch.Copy(r.Text);
        Notices.Result(true, "Bloom Lens", Tr($"{r.Lines.Count}줄 인식·복사 완료", $"Recognized and copied {r.Lines.Count} line(s)"), null);
    }
}
