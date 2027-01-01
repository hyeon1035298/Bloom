using System;
using System.Linq;
using System.Windows;
using Bloom.Browser;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// 설정 > 런처 › 웹 검색 › 북마크 폴더: what 브라우저 북마크 reads besides the browsers it finds itself, and how many it found.
internal sealed partial class SettingsView
{
    private void BookmarkRows(Settings s, string filter)
    {
        int found = collected is null ? Bookmarks.All().Count : 0; // collecting reads no browser's files
        string add = Tr("북마크 폴더 추가…", "Add Bookmark Folder…");
        var at = Here(add);
        void Change(Action change)
        {
            History.Change(at, change, Bookmarks.Forget);
            Settings.Save();
            Bookmarks.Forget();
            Build(lastFilter);
        }
        Add(add, Hover(Tr($"찾은 북마크 {found}개. 목록에 없는 브라우저는 프로필 폴더나 User Data 폴더를 고르세요", $"{found} bookmarks found. If your browser isn't listed, choose its profile or User Data folder"), Tr($"찾은 북마크 {found}개", $"{found} bookmarks found")), null, () =>
        {
            var dlg = new Microsoft.Win32.OpenFolderDialog { Title = Tr("북마크를 불러올 브라우저 폴더", "Browser folder to read bookmarks from") };
            if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
            Change(() =>
            {
                if (!s.BookmarkFolders.Contains(dlg.FolderName, StringComparer.OrdinalIgnoreCase)) s.BookmarkFolders.Add(dlg.FolderName);
            });
        }, null, filter);
        foreach (string dir in s.BookmarkFolders.ToList())
            Add(dir, Tr("누르면 목록에서 뺍니다", "Click to remove from the list"), null, () => Change(() => s.BookmarkFolders.Remove(dir)), null, filter);
    }
}
