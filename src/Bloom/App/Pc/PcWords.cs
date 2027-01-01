using Bloom.Native;

namespace Bloom.App;

/// Words that several of the system parts say.
internal static class PcWords
{
    public static string Checking => Tr("확인하는 중…", "Checking…");
    public static string On => Tr("켜짐", "On");
    public static string Off => Tr("꺼짐", "Off");
    public static string Stands(bool on) => on ? On : Off;
    public static string NotConnected => Tr("연결 안 됨", "Not connected");
    public static string NoOutput => Tr("출력 장치 없음", "No output device");
    public static string NoMicrophone => Tr("마이크 없음", "No microphone");

    /// The room left on a drive, in whole gigabytes or tenths of a terabyte.
    public static string Free(PcDrive drive)
    {
        const double Gigabyte = 1L << 30, Terabyte = 1024;
        double free = drive.Free / Gigabyte;
        string size = free >= 1000 ? $"{free / Terabyte:0.0} TB" : $"{free:0} GB";
        return Tr($"{size} 남음", $"{size} available");
    }

    /// Bits per second as megabits: a slow connection by tenths.
    public static string Megabits(double bits) => (bits / 1e6) switch
    {
        < 0.05 => "0",
        < 9.95 and var slow => $"{slow:0.0}",
        var fast => $"{fast:0}",
    };
}
