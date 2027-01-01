using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using static Bloom.Native.WinRt;

namespace Bloom.Native;

/// The system media controls of one desktop window. Slots after IInspectable follow Windows.Media.h.
internal sealed unsafe class MediaTransport : IDisposable
{
    private static readonly Guid Interop = new("ddb0472d-c911-4a1f-86d9-dc3d71a95f5a");
    private static readonly Guid Controls = new("99fa3ff4-1742-42a6-902e-087d41f965ec");
    private static readonly Guid Controls2 = new("ea98d2f6-7f3c-4af2-a586-72889808efb1");
    private static readonly Guid ButtonPressed = new("0557e996-7b23-5bae-aa81-ea0d671143a4");
    private static readonly Guid MusicProperties2 = new("00368462-97d3-44b9-b00f-008afcefaf18");
    private static readonly Guid ActivationFactory = new("00000035-0000-0000-c000-000000000046");
    private static readonly Guid TimelineProperties = new("5125316a-c3a2-475b-8507-93534dc88f15");
    private static readonly Guid RandomAccessStream = new("905a0fe1-bc53-11df-8c49-001e4fc686da");
    private static readonly Guid ReferenceStatics = new("857309dc-3fbf-4e7d-986f-ef3b1a07a964");

    // SystemMediaTransportControlsButton and MediaPlaybackStatus (not the global session's status).
    public const int Play = 0, Pause = 1, Next = 6, Previous = 7;
    private const int Closed = 0, Playing = 3, Paused = 4;
    private const int Enabled = First + 5, Status = First + 1, Update = First + 11;

    private readonly List<IntPtr> held = [];
    private readonly WinRtSubscription? buttons;
    private readonly IntPtr controls, display, extended, timeline;

    public MediaTransport(IntPtr window, Action<int> pressed)
    {
        List<IntPtr> temporary = [];
        try
        {
            KeepMta();
            IntPtr factory = Keep(temporary, Factory("Windows.Media.SystemMediaTransportControls", Interop));
            Guid iid = Controls;
            IntPtr result;
            Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, Guid*, IntPtr*, int>)Slot(factory, First))(factory, window, &iid, &result));
            controls = Keep(held, result);
            buttons = new(controls, First + 26, First + 27, ButtonPressed, (_, args) => pressed(GetInt(args, First)));
            display = Keep(held, Call(controls, First + 2)); // get_DisplayUpdater
            extended = Keep(held, As(controls, Controls2));
            IntPtr make = Keep(temporary, Factory("Windows.Media.SystemMediaTransportControlsTimelineProperties", ActivationFactory));
            timeline = Keep(held, As(Keep(temporary, Call(make, First)), TimelineProperties));
            Time(First + 1, 0); // StartTime
            Time(First + 5, 0); // MinSeekTime
            // The background play/pause key requires both capabilities. PlaybackStatus selects the action.
            Enable(First + 7, true);
            Enable(First + 11, true);
            Enable(Enabled, true);
        }
        catch
        {
            Dispose();
            throw;
        }
        finally { ReleaseAll(temporary); }
    }

    public void Dispose()
    {
        if (held.Count == 0) return;
        buttons?.Dispose();
        // Even if the window has already gone, release the subscription and every interface.
        _ = ((delegate* unmanaged[Stdcall]<IntPtr, int, int>)Slot(controls, Status))(controls, Closed);
        _ = ((delegate* unmanaged[Stdcall]<IntPtr, byte, int>)Slot(controls, Enabled))(controls, 0);
        ReleaseAll(held);
    }

    public void Playback(bool playing) =>
        Check(((delegate* unmanaged[Stdcall]<IntPtr, int, int>)Slot(controls, Status))(controls, playing ? Playing : Paused));

    public void Skips(bool next, bool previous)
    {
        Enable(First + 21, next);
        Enable(First + 19, previous);
    }

    private void Enable(int slot, bool on) =>
        Check(((delegate* unmanaged[Stdcall]<IntPtr, byte, int>)Slot(controls, slot))(controls, on ? (byte)1 : (byte)0));

    public void Timeline(TimeSpan position, TimeSpan length)
    {
        Time(First + 3, length.Ticks); // EndTime
        Time(First + 7, length.Ticks); // MaxSeekTime
        Time(First + 9, Math.Clamp(position.Ticks, 0, length.Ticks));
        Put(extended, First + 6, timeline); // UpdateTimelineProperties
    }

    private void Time(int slot, long ticks) =>
        Check(((delegate* unmanaged[Stdcall]<IntPtr, long, int>)Slot(timeline, slot))(timeline, ticks));

    public void Song(string title, string artist, string albumTitle, bool clear)
    {
        if (clear) Check(((delegate* unmanaged[Stdcall]<IntPtr, int>)Slot(display, First + 10))(display)); // ClearAll, including the last cover
        Check(((delegate* unmanaged[Stdcall]<IntPtr, int, int>)Slot(display, First + 1))(display, 1)); // MediaPlaybackType.Music
        List<IntPtr> properties = [];
        try
        {
            IntPtr music = Keep(properties, Call(display, First + 6)); // get_MusicProperties
            TextOf(music, First + 1, title);
            TextOf(music, First + 5, artist);
            TextOf(Keep(properties, As(music, MusicProperties2)), First + 1, albumTitle);
            Publish();
        }
        finally { ReleaseAll(properties); }
    }

    private static void TextOf(IntPtr obj, int slot, string text)
    {
        IntPtr value = HString(text);
        try { Put(obj, slot, value); }
        finally { FreeHString(value); }
    }

    /// Give Windows just the picture in memory, not the file or its path.
    public void Cover(byte[] png)
    {
        List<IntPtr> streams = [];
        try
        {
            IntPtr bytes = SHCreateMemStream(png, (uint)png.Length);
            if (bytes == IntPtr.Zero) return;
            Check(CreateRandomAccessStreamOverStream(Keep(streams, bytes), 0, in RandomAccessStream, out IntPtr stream));
            Keep(streams, stream);
            IntPtr factory = Keep(streams, Factory("Windows.Storage.Streams.RandomAccessStreamReference", ReferenceStatics));
            IntPtr reference;
            Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, int>)Slot(factory, First + 2))(factory, stream, &reference));
            Put(display, First + 5, Keep(streams, reference)); // Thumbnail
            Publish();
        }
        finally { ReleaseAll(streams); }
    }

    private static void Put(IntPtr obj, int slot, IntPtr value) =>
        Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)Slot(obj, slot))(obj, value));

    private void Publish() => Check(((delegate* unmanaged[Stdcall]<IntPtr, int>)Slot(display, Update))(display));

    [DllImport("shlwapi.dll")] private static extern IntPtr SHCreateMemStream(byte[] data, uint size);
    [DllImport("shcore.dll")] private static extern int CreateRandomAccessStreamOverStream(IntPtr stream, int options, in Guid iid, out IntPtr randomAccess);
}
