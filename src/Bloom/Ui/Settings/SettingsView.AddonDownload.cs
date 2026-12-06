using System;
using System.Windows;
using Bloom.Addons;
using Bloom.App;
using Bloom.Search;

namespace Bloom.Ui;

/// 설정 > 애드온: an add-on's download row, under its line (SettingsView.Addons). The taskbar add-on and the others come
/// from their repositories' latest GitHub releases (AddonCatalog, AddonLatest, AddonDownload); the installer carries none
/// of them.
internal sealed partial class SettingsView
{
    /// Under an add-on's line (its first 받기 is on the line itself, AddonGet): how far a look or a download is, why one failed (with
    /// 다시 받기 for a first download; a newer version is 애드온 목록's 업데이트 (n), SettingsView.Addons), and while it is
    /// failing, a way to report it in its repository. `name`: the add-on's name in the rows. Not while the launcher's
    /// search collects. Works in a dev or QA copy too (into its own data folder): its switch still starts nothing there.
    private void AddonDownload(Addon addon, string name, AddonStatus status, string filter)
    {
        if (collected is not null || addon.Catalog is not { } catalog) return;
        var fetch = addon.Fetch;
        void Get()
        {
            _ = AddonHub.Update(addon);
            Build(lastFilter);
        }
        if (fetch.Busy)
        {
            long done = fetch.Done, total = fetch.Total;
            if (total < 0 && done == 0)
                Add(Tr($"{name} 새 버전 확인 중", $"Checking for {name} updates"), Tr("GitHub 릴리스", "GitHub Releases"), null, null, null, filter);
            else
                Add(Tr($"{name} 받는 중", $"Downloading {name}"), total > 0 ? $"{fetch.Percent}% · {Engine.Size(done)} / {Engine.Size(total)}" : Engine.Size(done),
                    null, null, null, filter);
            return;
        }
        var offer = addon.Offer();
        // one here (downloaded, or broken) gets a newer version from 애드온 목록's 업데이트 (n), a failed one too; a failed
        // look while the version here is the latest is said nowhere: it is tried again tomorrow. One not here yet has its
        // 받기 on its own line (AddonGet).
        bool here = addon.Manifest is not null || addon.Broken;
        if (fetch.Failed is { } why && (offer is not null || addon.Manifest is null))
            Add(Tr($"{name} 받기 실패", $"Failed to download {name}"), FailureText(why), here ? null : RowButton(Tr("다시 받기", "Retry Download"), Get),
                here ? null : Get, null, filter);
        if (addon.Manifest is { } m && status.State is AddonState.SafeMode or AddonState.Stopped or AddonState.Broken or AddonState.PortCrashed)
        {
            void Report() => Launch.Open(IssueUrl(catalog, m.Version, status.State));
            Add(Tr("GitHub에 문제 알리기", "Report an Issue on GitHub"), Tr("이 애드온 저장소에 이슈를 엽니다 · 버전과 상태가 미리 채워집니다", "Opens an issue in this add-on's repository · Version and status are pre-filled"),
                RowButton(Tr("이슈 열기", "Open Issue"), Report), Report, null, filter);
        }
    }

    /// An add-on this Bloom doesn't have yet, with no look or download under way and none failed: its 받기 (with the
    /// release's size when read), which sits on the add-on's own line before its switch (AddonLine), so the list shows
    /// one line per add-on. Null otherwise, and while the launcher's search collects.
    private FrameworkElement? AddonGet(Addon addon)
    {
        if (collected is not null || addon.Catalog is null || addon.Manifest is not null || addon.Broken) return null;
        var fetch = addon.Fetch;
        if (fetch.Busy || fetch.Failed is not null) return null;
        void Get()
        {
            _ = AddonHub.Update(addon);
            Build(lastFilter);
        }
        string get = Tr("받기", "Download");
        var b = RowButton(addon.Offer() is { } first ? $"{get} · {Engine.Size(first.Size)}" : get, Get);
        b.ToolTip = Tr("GitHub 릴리스에서 받아 Bloom이 확인한 뒤 설치합니다", "Downloaded from GitHub Releases, verified by Bloom, and installed");
        return b;
    }

    /// A new issue in the add-on's repository, its title and body filled in with the add-on's id, version and status,
    /// Bloom's version and Windows' (nothing else: no path, name or log), for the user to finish and send on GitHub.
    internal static string IssueUrl(AddonCatalog.Entry catalog, string version, AddonState state)
    {
        string title = $"{catalog.Id} {version}: {state}";
        string body = $"Add-on: {catalog.Id} {version}\nStatus in Bloom: {state}\nBloom: {Addon.Bloom}\nWindows: {Environment.OSVersion.Version}\n\nWhat happened:\n";
        return $"{catalog.Page}/issues/new?title={Uri.EscapeDataString(title)}&body={Uri.EscapeDataString(body)}";
    }

    /// The download row's line for a failure (AddonConsent.StatusText says it too).
    internal static string FailureText(AddonFailure why) => why switch
    {
        AddonFailure.Network => Tr("인터넷 연결을 확인하고 다시 받으세요", "Check your internet connection and try downloading again"),
        AddonFailure.Missing => Tr("아직 받을 수 있는 릴리스가 없습니다", "No release is available for download yet"),
        AddonFailure.Hash => Tr("받은 파일이 릴리스가 알린 파일과 달라 설치하지 않았습니다", "The downloaded file did not match the release checksum and was not installed"),
        AddonFailure.Content => Tr("받은 파일 안의 내용이 올바르지 않아 설치하지 않았습니다", "The downloaded archive contents were invalid and were not installed"),
        _ => Tr("받은 파일을 저장하지 못했습니다 · 디스크 공간을 확인하세요", "Could not save the downloaded file · Check your disk space"),
    };
}
