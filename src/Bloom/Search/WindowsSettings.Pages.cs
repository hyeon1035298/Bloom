using System;
using System.Collections.Generic;

namespace Bloom.Search;

internal static partial class WindowsSettings
{
    /// Windows' names of the Settings app's pages (without their "SettingsPage") and the ms-settings: address each opens by.
    /// Its list says which addresses lie on a page only in newer versions, and there not which one is the page itself.
    private const string PageAddresses = """
        A9 recall, AIComponents aicomponents, About about, AccountsEmailApp emailandaccounts, AccountsPicture yourinfo, AccountsSync backup,
        AccountsUsers otherusers, Activate activation, AdvancedApps advanced-apps, AdvancedSystemSettings developers, AppActions appactions,
        AppBrowserProtection apps-appbrowserprotection, AppUpdates appupdate, AppsDefaults defaultapps, AppsForWebsites appsforwebsites,
        AppsNotifications notifications, Audio sound, Background personalization-background, C2D clicktodo, Clipboard clipboard, CloudPC privacy-cloudpc,
        Colors personalization-colors, Colors2 personalization-colors, Continuum project, DeviceEncryption deviceencryption, Devices bluetooth,
        DevicesCameras camera, DevicesDL personalization-lighting, DevicesKeyboard devices-keyboard, DevicesMobileDevices mobile-devices, DevicesPen pen,
        DevicesPrinters printers, DevicesTouch devices-touch, DevicesTouchpad devices-touchpad, EaseOfAccessAudio easeofaccess-audio,
        EaseOfAccessClosedCaptioning easeofaccess-closedcaptioning, EaseOfAccessColorFilter easeofaccess-colorfilter,
        EaseOfAccessEyeGaze easeofaccess-eyecontrol, EaseOfAccessHearingAids easeofaccess-hearingaids, EaseOfAccessHighContrast easeofaccess-highcontrast,
        EaseOfAccessKeyboard easeofaccess-keyboard, EaseOfAccessMagnifier easeofaccess-magnifier, EaseOfAccessMouse easeofaccess-mouse,
        EaseOfAccessMousePointer easeofaccess-mousepointer, EaseOfAccessNarrator easeofaccess-narrator, EaseOfAccessReadingAssist easeofaccess-readingassist,
        EaseOfAccessScreenTint easeofaccess-screentint, EaseOfAccessSpeechRecognition easeofaccess-speechrecognition,
        EaseOfAccessTextCursor easeofaccess-cursor, EaseOfAccessTextSize easeofaccess-display, EaseOfAccessVisualEffects easeofaccess-visualeffects,
        FindMyDevice findmydevice, Flights windowsinsider, Focus quiethours, Fonts fonts, GameBar gaming-gamebar, GameDVR gaming-gamedvr,
        GameMode gaming-gamemode, GamingPosture gaming-fullscreen, InstalledApps appsfeatures, LockScreenOld lockscreen, Maps maps, MultiTasking multitasking,
        NetworkAirplaneMode network-airplanemode, NetworkDialup network-dialup, NetworkDirectAccess network-directaccess, NetworkEthernet network-ethernet,
        NetworkManageAdapterOptions network-advancedsettings, NetworkMobileBroadband network-cellular, NetworkMobileHotspot network-mobilehotspot,
        NetworkProxy network-proxy, NetworkVPN network-vpn, NetworkWiFi network-wifi, NetworkWorkplace workplace, OptionalFeatures optionalfeatures,
        OtherUsers otherusers, PCSystemAutoPlay autoplay, PCSystemBluetooth bluetooth, PCSystemDeviceSettings mousetouchpad, PCSystemDevices connecteddevices,
        PCSystemDisplay display, PasskeysManagement savedpasskeys, PersonalizationTextInput personalization-textinput,
        PersonalizeCopilot personalization-copilot, PowerAndBattery powersleep, PrivacyAccountInfo privacy-accountinfo,
        PrivacyActivityHistory privacy-activityhistory, PrivacyAppDiagnostics privacy-appdiagnostics,
        PrivacyAppRequestedDownloads privacy-automaticfiledownloads, PrivacyBackgroundApps privacy-backgroundapps,
        PrivacyBroadFileSystemAccess privacy-broadfilesystemaccess, PrivacyCalendar privacy-calendar, PrivacyCallHistory privacy-callhistory,
        PrivacyContacts privacy-contacts, PrivacyCustomPeripherals privacy-customdevices, PrivacyDocuments privacy-documents,
        PrivacyDownloadsFolder privacy-downloadsfolder, PrivacyEmail privacy-email, PrivacyForegroundTextAccess privacy-foregroundtextaccess,
        PrivacyGaze privacy-eyetracker, PrivacyGeneral privacy-general, PrivacyGraphicsCaptureProgrammatic privacy-graphicscaptureprogrammatic,
        PrivacyGraphicsCaptureWithoutBorder privacy-graphicscapturewithoutborder, PrivacyHumanPresence privacy-presencesensing,
        PrivacyLocation privacy-location, PrivacyMessaging privacy-messaging, PrivacyMicrophone privacy-microphone, PrivacyMotionData privacy-motion,
        PrivacyMusicLibrary privacy-musiclibrary, PrivacyNotifications privacy-notifications, PrivacyPasskeys privacy-passkeys,
        PrivacyPersonalization privacy-speechtyping, PrivacyPhoneCall privacy-phonecalls, PrivacyPictures privacy-pictures, PrivacyRadios privacy-radios,
        PrivacySIUFSettings privacy-feedback, PrivacySpeech privacy-speech, PrivacySystemAIModels privacy-systemaimodels, PrivacyTasks privacy-tasks,
        PrivacyVideos privacy-videos, PrivacyVoiceActivation privacy-voiceactivation, PrivacyWebcam privacy-webcam, RadialController wheel,
        RationalizedSearchSettings search, RemoteDesktop remotedesktop, RestoreMusUpdate windowsupdate, RestoreOneBackup backup, RestoreRestore recovery,
        Resume system-resume, SearchIndex cortana-windowssearch, SearchPermissionsAndHistory search-permissions, SecurityBaselineCheck security-baseline,
        SecurityDeviceProtection security-deviceprotection, SecurityVirusThreat security-virusandthreatprotection, SharedExperiences crossdevice,
        SignInOptions signinoptions, Speech speech, Start personalization-start, Start2 personalization-start, Startup startupapps,
        StorageSenseStorageOverview storagesense, SystemComponents systemcomponents, Taskbar taskbar, Themes themes, TimeRegionDateTime dateandtime,
        TimeRegionKeyboard typing, TimeRegionLanguage regionlanguage, TimeRegionSpelling typing, Troubleshoot troubleshoot, Usb usb, UserIntent deviceusage,
        Video videoplayback, WindowsDefender windowsdefender, WorkAccess workplace, YourFamilyGroup family-group
        """;

    private static Dictionary<string, string> Addresses()
    {
        var all = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string pair in PageAddresses.Split([',', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (pair.Split(' ') is [var page, var address]) all[page] = address;
        return all;
    }
}
