using System;
using System.Windows;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// The right column's pages every tool has: a run under way with its steps, and a run that ended with nothing to show.
internal static class StudioPages
{
    /// The steps of the run with 정지 at the foot, and over it what is under way right now where the steps do not say it
    /// (`now`). The caller lets `steps` go with the page.
    public static StudioProps Running(StudioProps page, StudioProgress steps, Action stop, FrameworkElement? now = null)
    {
        var key = StudioLook.Big(G.Stop, Tr("정지", "Stop"), stop, main: false);
        return page
            .Clear()
            .Title(Tr("만드는 중", "Working"), null, steps.Whole)
            .Section(null, null, steps)
            .Foot(now is null ? [key] : [now, key]);
    }

    /// Why there is no result, and 다시 시도.
    public static StudioProps Failed(StudioProps page, LabKind kind, string message, Action retry) => page
        .Clear()
        .Title(LabKindText.Name(kind))
        .Section(null, null, StudioProps.Selectable(message))
        .Section(null, null, StudioLook.Big(G.Restart, Tr("다시 시도", "Retry"), retry));

    /// The start's foot: 시작 when what it needs is in, else what is missing; `note` over it.
    public static UIElement[] Start(string? missing, Action start, string? note = null)
    {
        if (missing is not null) return [StudioProps.Words(missing, faint: true)];
        var key = StudioLook.Big(null, Tr("시작", "Start"), start);
        if (note is null) return [key];
        var words = StudioProps.Words(note, faint: true);
        words.Margin = new Thickness(2, 0, 2, 10);
        return [words, key];
    }
}
