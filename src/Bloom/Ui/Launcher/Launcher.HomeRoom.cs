using System;
using System.Windows;
using System.Windows.Threading;
using Bloom.App;
using Bloom.Core;

namespace Bloom.Ui;

internal sealed partial class Launcher
{
    /// The whole body before zoom, including what the drawer covers: editing moves no line.
    private Size BodySize
    {
        get
        {
            if (body.ActualWidth > 0 && body.ActualHeight > 0) return new Size(body.ActualWidth, body.ActualHeight);
            // The prepared frame already has its rim, even before the body has been arranged.
            var edge = frame.BorderThickness;
            double width = double.IsFinite(Width) ? Width / Theme.Scale : Settings.Current.Width;
            double height = double.IsFinite(Height) ? Height / Theme.Scale : Settings.Current.Height;
            return new Size(Math.Max(0, width - edge.Left - edge.Right), Math.Max(0, height - LauncherSpace.Bands - edge.Top - edge.Bottom));
        }
    }

    private bool roomQueued;

    private void WireHomeRoom()
    {
        body.SizeChanged += (_, _) =>
        {
            if (roomQueued || homeGrid.Sheet is not { Live: true }) return;
            roomQueued = true;
            Dispatcher.BeginInvoke(() =>
            {
                roomQueued = false;
                if (!IsShowing || Mode != Mode.Root || box.Text.Length > 0 || homeGrid.Sheet is not { Live: true } sheet || sheet.Window == BodySize) return;
                if (Held) refreshAfterHold = true;
                else Refresh(true, still: true);
            }, DispatcherPriority.Background);
        };
    }
}
