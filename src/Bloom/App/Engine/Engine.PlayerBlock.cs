using Bloom.Core;
using Bloom.Music;
using Bloom.Search;

namespace Bloom.App;

/// The home's 플레이어 block: the song playing now (Bloom's own, or another app's while Bloom plays none) with previous,
/// play and next (HomePlayer).
internal sealed partial class Engine
{
    private Section PlayerBlock(HomeWidget w)
    {
        if (!glancing) HomePlayer.Sync(); // just turned on (홈 편집), or unfolded: watched from now
        var now = SongShown;
        // a made-up song (the recording mode, QA) steers nothing and opens nothing: the real player would show the user's
        // own song
        System.Action<PlayerOp>? press = HomePlayer.Live ? op => NowPlaying.Press(now.Other, op) : null;
        System.Action? open = HomePlayer.Live ? () => host.Tools.Open("player") : null;
        if (w.Collapsed) return new Section(Home.Name(w.Key)); // its header is all there is
        return new Section(null) { WidgetKey = $"{HomePlayer.Live}:{now.Key}", Size = _ => Ui.PlayerPlaces.Size, Lay = spot => Ui.PlayerView.In(spot, now, open, press) };
    }
}
