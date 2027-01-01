using System;
using System.Runtime.InteropServices;
using static Bloom.Native.CoreAudio;

namespace Bloom.Native;

/// How loud the microphone is that was the default one when this was opened. Windows announces it nowhere: ask at the pace
/// of the picture, while it is seen.
internal sealed class SoundMeter : IDisposable
{
    private readonly IAudioMeterInformation meter;
    /// Kept open so that there is something to measure.
    private readonly IAudioClient? recording;

    private SoundMeter(IAudioMeterInformation meter, IAudioClient? recording) => (this.meter, this.recording) = (meter, recording);

    /// Windows measures only while a program records: for a microphone nobody uses this stays 0. With `listen` it is opened
    /// here too, without reading what it hears; Windows shows its microphone sign in the taskbar for as long as this is
    /// kept. Null: there is no microphone, or the user keeps desktop apps from it.
    public static SoundMeter? Open(bool listen)
    {
        try
        {
            var device = DefaultDevice(Enumerator(), mic: true);
            if (Activate<IAudioMeterInformation>(device) is not { } meter) return null;
            return listen ? Listen(device!, meter) : new SoundMeter(meter, null);
        }
        catch (Exception e) when (e is COMException or InvalidCastException)
        {
            Core.Log.Error("microphone level", e);
            return null;
        }
    }

    private static SoundMeter? Listen(IMMDevice device, IAudioMeterInformation meter)
    {
        if (Activate<IAudioClient>(device) is not { } client) return null;
        if (client.GetMixFormat(out IntPtr format) == 0)
        {
            int opened = client.Initialize(0 /* AUDCLNT_SHAREMODE_SHARED */, 0, 0, 0, format, IntPtr.Zero);
            Marshal.FreeCoTaskMem(format);
            if (opened == 0 && client.Start() == 0) return new SoundMeter(meter, client);
        }
        Marshal.ReleaseComObject(client);
        return null;
    }

    /// The loudest of the last moment, 0 to 1.
    public double Peak() => meter.GetPeakValue(out float peak) == 0 ? Math.Clamp(peak, 0, 1) : 0;

    public void Dispose()
    {
        if (recording is not null)
        {
            _ = recording.Stop();
            Marshal.ReleaseComObject(recording);
        }
        Marshal.ReleaseComObject(meter);
    }
}
