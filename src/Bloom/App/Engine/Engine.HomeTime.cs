using System;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

internal sealed partial class Engine
{
    /// A retained face can outlive the snapshot it was made from. Apply its edit to the block now on the home.
    private void ChangeBlock(Section section, Action<HomeWidget> edit)
    {
        if (section.HomeKey is not { } key || Home.Of(key) is not { } saved) return;
        HomeHistory.Step(key, () =>
        {
            edit(saved);
            Settings.Save();
        });
        host.Window.Refresh(true);
    }

    private Section TimeBlock(HomeWidget w)
    {
        bool heading = w.Key == "heading";
        var block = new Section(Home.Name(w.Key))
        {
            Head = HomeHead.None,
            WidgetKey = heading ? $"{w.Heading?.Length}:{w.Heading}{w.HeadingTail?.Length}:{w.HeadingTail}" : null,
            Size = _ => DayClock.Sizes(heading),
        };
        block.Lay = at =>
        {
            var clock = new DayClock(at, w);
            if (!heading && !Features.Shows("cmd:calendar")) return HomeBody.Filling(clock);
            void Open()
            {
                if (heading) EditHeading(block, w);
                else host.Window.OpenCalendar(DateTime.Today);
            }
            var hit = new InvokeBorder(Open) { Child = clock, Background = System.Windows.Media.Brushes.Transparent, ToolTip = block.Title };
            hit.TakePointer();
            return HomeBody.Filling(hit);
        };
        return block;
    }

    private void EditHeading(Section block, HomeWidget w)
    {
        var form = new FormSpec { Title = Home.Name(w.Key) };
        form.Fields.Add(new FormField { Label = Home.Name(w.Key), Value = w.Heading ?? "", Hint = Tr("오늘", "Today"), Optional = true });
        form.Fields.Add(new FormField { Label = Tr("내용", "Content"), Value = w.HeadingTail ?? "", Hint = DayTitle(DateTime.Today), Optional = true });
        form.Done = f =>
        {
            ChangeBlock(block, saved =>
            {
                saved.Heading = f[0].Length > 0 ? f[0] : null;
                saved.HeadingTail = f[0].Length == 0 && f[1].Length == 0 ? null : f[1];
            });
            host.Window.Go(Mode.Root);
        };
        host.Window.StartForm(form);
    }
}
