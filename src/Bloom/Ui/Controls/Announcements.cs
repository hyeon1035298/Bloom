using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;

namespace Bloom.Ui;

/// A short update on a visible control, without taking the keyboard away from the input that caused it.
internal static class Announcements
{
    public static bool Listening => AutomationPeer.ListenerExists(AutomationEvents.Notification);

    public static void Say(UIElement source, string words, string activity)
    {
        if (!source.IsVisible || words.Length == 0 || !Listening) return;
        UIElementAutomationPeer.CreatePeerForElement(source)?.RaiseNotificationEvent(
            AutomationNotificationKind.Other, AutomationNotificationProcessing.MostRecent, words, activity);
    }
}
