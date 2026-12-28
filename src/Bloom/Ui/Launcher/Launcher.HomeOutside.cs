using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using Bloom.App;
using Bloom.Core;
using Bloom.Native;

namespace Bloom.Ui;

/// The home for 설정 › 런처 › 홈 블록: a picture of it, and the way into 홈 편집.
internal sealed partial class Launcher
{
    /// The launcher in front with the home being edited; `finished`: its drawer open at the finished homes.
    public void EditHome(bool finished)
    {
        host.OpenView(Mode.Root);
        if (!IsActive) Unattended.Activate(this); // it was on the screen already, under the settings
        if (!HomeEditing) ToggleHomeEdit();
        if (!finished) return;
        PickDrawerTab(HomesTab);
        drawer?.ShowTab(HomesTab);
        if (drawerFolded || panel is not null) PressFold(false);
    }

    /// Draws `home` as the pictures of the finished homes are (DrawParts), as large as `card`, and hands it over; an
    /// iterator for HomePictures.
    public IEnumerable<TimeSpan> DrawHome(HomeState home, Size card, Action<ImageSource> made)
    {
        var parts = Off(home, () => Engine.Glance(home));
        yield return TimeSpan.Zero;
        double list = homeGrid.ActualWidth > 0 ? homeGrid.ActualWidth : body.ActualWidth > 0 ? body.ActualWidth : Width / Theme.Scale;
        foreach (var wait in DrawParts(home, parts, true, card, list, made)) yield return wait;
    }
}
