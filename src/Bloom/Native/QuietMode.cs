using System;
using System.Runtime.InteropServices;
using static Bloom.Native.WinRt;

namespace Bloom.Native;

/// Windows' do not disturb, read only: Windows offers no function to turn it. It is turned in its settings. A focus session
/// turns it on as well.
internal static class QuietMode
{
    private static readonly Guid IID_IToastNotificationManagerStatics5 = new("d6f5f569-d40d-407c-8989-88cab42cfd14"), IID_IToastNotificationManagerForUser3 = new("3efcb176-6cc1-56dc-973b-251f7aacb1c5");
    private static readonly Guid ModeChanged = new("821bdf6b-029a-5299-93f3-3077b2ee5e33"); // TypedEventHandler<ToastNotificationManagerForUser, Object>

    /// Null before Windows 11, which does not say. Blocks.
    public static bool? Read() => WithManager(manager => (bool?)(GetInt(manager, First) != 0 /* all notifications are shown */)); // get_NotificationMode

    /// Tells on a thread of Windows'. Null: Windows does not announce it.
    public static IDisposable? Watch(Action changed) => WithManager(manager => new WinRtSubscription(manager, First + 1, First + 2, ModeChanged, (_, _) => changed()));

    private static T? WithManager<T>(Func<IntPtr, T> use)
    {
        IntPtr statics = IntPtr.Zero, manager = IntPtr.Zero, newer = IntPtr.Zero;
        try
        {
            KeepMta();
            statics = Factory("Windows.UI.Notifications.ToastNotificationManager", IID_IToastNotificationManagerStatics5);
            manager = Call(statics, First); // GetDefault
            newer = As(manager, IID_IToastNotificationManagerForUser3);
            return use(newer);
        }
        catch (Exception e)
        {
            Core.Log.Error("do not disturb", e);
            return default;
        }
        finally
        {
            foreach (IntPtr held in new[] { newer, manager, statics })
                if (held != IntPtr.Zero) Marshal.Release(held);
        }
    }
}
