using System;
using System.Collections.Generic;

namespace Bloom.App;

/// The sliders whose values are on their way to a PC that takes long for each: one at a time for a slider, and of those
/// asked for meanwhile the last.
internal sealed class Slides
{
    /// What a slider still has to give: a value, or after its last one the muting; neither: it is done.
    public readonly record struct Left(double? Percent, bool? Muted);

    private sealed class Slide(Knob knob, long id)
    {
        public Knob Knob { get; } = knob;
        public long Id { get; } = id;
        public double? Waiting;
        /// The sound went off or on after the last value and waits for it: a value can turn a sound on.
        public bool? Mute;
    }

    private readonly List<Slide> slides = [];
    private long lastId;

    private Slide? Of(Knob knob) => slides.Find(s => s.Knob == knob);

    /// Its values are on their way: what is read of it meanwhile is older than what it shows.
    public bool IsBusy(Knob knob) => Of(knob) is not null;

    /// Tells this slide of the knob from the next: the same one can move again before a write of the last slide is done.
    public long? IdOf(Knob knob) => Of(knob)?.Id;

    /// The slider went to `percent`. True: that is to be written now.
    public bool Put(Knob knob, double percent)
    {
        if (Of(knob) is not { } slide)
        {
            slides.Add(new Slide(knob, ++lastId));
            return true;
        }
        if (knob.Unmutes(percent)) slide.Mute = null;
        slide.Waiting = percent;
        return false;
    }

    /// Its sound goes off or on. True: that is to be done now, and does not come after the slider's values.
    public bool Mute(Knob knob, bool muted)
    {
        if (Of(knob) is not { } slide) return true;
        slide.Mute = muted;
        return false;
    }

    /// The value it gave last is written: what comes next.
    public Left Written(Knob knob)
    {
        if (Of(knob) is not { } slide) return default;
        if (slide.Waiting is { } percent)
        {
            slide.Waiting = null;
            return new Left(percent, null);
        }
        slides.Remove(slide);
        return new Left(null, slide.Mute);
    }

    /// Lets go of the sliders `leaving` names. What each still had to give is to be done at once, in this order.
    public List<(Knob Knob, Left Left)> Flush(Predicate<Knob> leaving)
    {
        var all = new List<(Knob, Left)>();
        foreach (var slide in slides.FindAll(s => leaving(s.Knob)))
        {
            slides.Remove(slide);
            all.Add((slide.Knob, new Left(slide.Waiting, slide.Mute)));
        }
        return all;
    }
}
