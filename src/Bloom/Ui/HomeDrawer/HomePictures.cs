using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;
using Bloom.Core;

namespace Bloom.Ui;

/// The pictures of 홈 편집's drawer, kept in memory alone and gone with it. They are drawn one after another, a step of one
/// at each turn in which nothing else happens, so that neither the opening nor a move of the pointer waits for them.
/// `draw` draws the picture of an id, which it hands over with Keep: an iterator that says before each further step how
/// long to wait with it.
internal sealed class HomePictures(Dispatcher dispatcher, Func<string, IEnumerable<TimeSpan>> draw)
{
    private readonly Dictionary<string, HomePicture> kept = [];
    private readonly HashSet<string> failed = [];
    private readonly List<string> wanted = [];
    private IEnumerator<TimeSpan>? drawing;
    private string? now; // the id it draws
    private bool queued;

    /// A picture is there.
    public event Action<string>? Made;

    public HomePicture? Of(string id) => kept.GetValueOrDefault(id);

    public void Keep(string id, HomePicture picture)
    {
        kept[id] = picture;
        Made?.Invoke(id);
    }

    /// Draws `ids` next, in their order, in the place of what was wanted before and is not begun.
    public void Want(IEnumerable<string> ids)
    {
        wanted.Clear();
        wanted.AddRange(ids.Where(id => id != now && !kept.ContainsKey(id) && !failed.Contains(id)).Distinct());
        Queue(TimeSpan.Zero);
    }

    /// What `id` stands for is another now: its picture is drawn anew when it is wanted next.
    public void Forget(string id)
    {
        kept.Remove(id);
        failed.Remove(id);
        if (now != id) return;
        drawing?.Dispose();
        (drawing, now) = (null, null);
    }

    /// Draws no more until asked again; what is begun is left.
    public void Rest()
    {
        wanted.Clear();
        drawing?.Dispose();
        (drawing, now) = (null, null);
    }

    private void Queue(TimeSpan wait)
    {
        if (queued || drawing is null && wanted.Count == 0) return;
        queued = true;
        if (wait <= TimeSpan.Zero)
        {
            dispatcher.BeginInvoke(Step, DispatcherPriority.ContextIdle);
            return;
        }
        var later = new DispatcherTimer(DispatcherPriority.ContextIdle, dispatcher) { Interval = wait };
        later.Tick += (_, _) =>
        {
            later.Stop();
            Step();
        };
        later.Start();
    }

    private void Step()
    {
        queued = false;
        if (drawing is null)
        {
            if (wanted.Count == 0) return;
            now = wanted[0];
            wanted.RemoveAt(0);
            drawing = draw(now).GetEnumerator();
        }
        var wait = TimeSpan.Zero;
        try
        {
            if (drawing.MoveNext()) wait = drawing.Current;
            else (drawing, now) = (null, null);
        }
        catch (Exception e)
        {
            Log.Error("home picture " + now, e); // the tile keeps its name; what cannot be drawn is not tried again
            failed.Add(now!);
            (drawing, now) = (null, null);
        }
        Queue(wait);
    }
}
