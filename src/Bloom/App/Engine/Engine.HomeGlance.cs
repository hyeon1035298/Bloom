using System.Collections.Generic;
using System.Linq;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Music;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// A home that is only looked at (홈 편집's drawer): one pointed at there and shown in the place of the user's, or drawn
/// small for a picture. It is made as RootEmpty makes the user's, but nothing starts for it: no numbers are asked for, no
/// logs read, no player watched. In a picture a block the user has nothing for is made of samples (HomeSamples).
internal sealed partial class Engine
{
    private bool glancing, sampling, sampled;

    /// The blocks of `home` as they would show now.
    internal List<Section> Glance(HomeState home) => Glance(home, false);

    /// The blocks of `home` for a picture; `sample`: some of them are made up.
    internal List<Section> Glance(HomeState home, out bool sample)
    {
        var made = Glance(home, true);
        sample = sampled;
        return made;
    }

    private List<Section> Glance(HomeState home, bool samples)
    {
        (glancing, sampling, sampled) = (true, samples, false);
        try
        {
            return Home.As(home, () => RootEmpty([]));
        }
        finally
        {
            glancing = sampling = false;
        }
    }

    private List<UsageAccount> AccountsShown => sampling && AiUsage.Accounts.Count == 0 ? HomeSamples.Accounts : AiUsage.Accounts;

    private List<TimerEntry> TimersShown => sampling && !Timers.Waiting.Any() ? HomeSamples.Timers : [.. Timers.Waiting];

    private NowPlaying.Song SongShown => HomePlayer.Now() is var now && sampling && !now.Has ? HomeSamples.Song : now;

    private bool TokensSampled => sampling && HomeSamples.NoTokens;

    /// Block `w` with samples in it, where `sections` from `before` on has nothing of the user's for it.
    private void Sample(HomeWidget w, List<Section> sections, int before)
    {
        var built = sections.Count > before ? sections[^1] : null;
        if (w.Collapsed || !HomeSamples.Needed(w.Key, built)) return;
        sampled = true;
        int count = Home.Count(w);
        var block = w.Key switch
        {
            Home.FavoritesKey or Home.MostUsedKey => new Section(Home.Name(w.Key)) { Strip = true },
            "notes" or "boards" => built!,
            _ => new Section(Home.Name(w.Key)),
        };
        IEnumerable<ResultItem> rows;
        switch (w.Key)
        {
            case Home.FavoritesKey or Home.MostUsedKey or "commands":
                rows = HomeSamples.Commands(w.Key).Select(FromSys);
                break;
            case "recent" or "recentfiles":
                rows = HomeSamples.Files;
                break;
            case "clipboard":
                rows = HomeSamples.Copied.Select(FromClip).Select(c =>
                {
                    c.Subtitle = null;
                    return c;
                });
                break;
            case "threads":
                rows = HomeSamples.Chats.Select(FromChat);
                break;
            case "aiwork":
                ListWork(block, HomeSamples.Work, [], _ => { }, _ => { });
                rows = [];
                break;
            case "t3projects":
                rows = HomeSamples.Projects.Select(p => ProjectRow("sample:" + p.Title, p.Title, p.Chat, p.At));
                break;
            case "notes":
                block.Items.Clear(); // 새 메모, which is there only while there are none
                rows = HomeSamples.Notes.Select(HomeNote);
                break;
            case "boards":
                rows = HomeSamples.Boards.Select(BoardRow);
                break;
            default:
                return; // the block is made of the samples already (AccountsShown, TimersShown, SongShown, TokenBlock)
        }
        block.Items.InsertRange(0, count > 0 ? rows.Take(count) : rows);
        if (w.Key == "t3projects") ProjectsOnHome(block);
        if (built is not null) sections.Remove(built);
        sections.Add(block);
    }
}
