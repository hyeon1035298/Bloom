using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Bloom.Native;

namespace Bloom.Ui;

/// Bloom's cards over the screen (the notices, a timer that came due) stay out of the captures and recordings Bloom makes:
/// while one is being made Windows leaves them out of every picture of the screen, and they stay on the screen as they are.
/// The rest of the time a screen shared by another app has them in it. The UI thread only.
internal static class UnseenCards
{
    private static readonly HashSet<Window> cards = [];
    private static int takes; // the captures and recordings being made: one can be made during the other

    // a card's tooltip repeats its words in a window of its own
    static UnseenCards() => EventManager.RegisterClassHandler(typeof(ToolTip), ToolTip.OpenedEvent, new RoutedEventHandler((sender, _) =>
    {
        if (takes > 0 && sender is ToolTip { PlacementTarget: { } of } tip && Window.GetWindow(of) is { } card && cards.Contains(card)
            && PresentationSource.FromVisual(tip) is HwndSource window) Win32.HideFromCapture(window.Handle);
    }));

    /// `card`, which has its handle, is one of them until it closes.
    public static void Add(Window card)
    {
        cards.Add(card);
        card.Closed += (_, _) => cards.Remove(card);
        if (takes > 0) Set(card, true);
    }

    /// A capture or a recording is being made until the result is disposed of.
    public static IDisposable Hold()
    {
        if (takes++ == 0) SetAll(true);
        return new Take();
    }

    private static void SetAll(bool unseen)
    {
        foreach (var card in cards) Set(card, unseen);
    }

    private static void Set(Window card, bool unseen) => Win32.HideFromCapture(new WindowInteropHelper(card).Handle, unseen);

    private sealed class Take : IDisposable
    {
        private bool done;

        public void Dispose()
        {
            if (done) return;
            done = true;
            if (--takes == 0) SetAll(false);
        }
    }
}
