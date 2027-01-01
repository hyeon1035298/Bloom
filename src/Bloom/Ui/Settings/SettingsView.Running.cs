using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

internal sealed partial class SettingsView
{
    /// Add-ons store executable names; clipboard history stores the program name shown on a copy.
    private void RunningRow(string title, LineWords sub, string filter, Func<Process, string?> nameOf,
        Func<IEnumerable<string>> taken, Action<string> picked, int most = int.MaxValue)
    {
        FrameworkElement button = null!;
        button = RowButton(Tr("실행 중에서 고르기", "Pick from Running Apps"), Pick);
        Add(title, sub, button, Pick, null, filter);

        async void Pick()
        {
            if (!button.IsEnabled) return;
            button.IsEnabled = false;
            try
            {
                // Reading file descriptions may wait for the drive. The row may be gone by then.
                var names = await Task.Run(() => RunningNames(nameOf));
                if (!button.IsVisible || Window.GetWindow(button) is not { IsActive: true }) return;
                var items = names.Except(taken(), StringComparer.OrdinalIgnoreCase).Take(most).Select(n => new ActionItem
                {
                    Title = n,
                    Glyph = G.App,
                    Run = () => picked(n),
                }).ToList();
                if (items.Count > 0) OpenMenu(items, button);
                else ConfirmWindow.Tell(Window.GetWindow(button), title, Tr("검색된 앱 없음", "No matching apps"));
            }
            catch (Exception ex)
            {
                Log.Error("running apps", ex);
            }
            finally
            {
                button.IsEnabled = true;
            }
        }
    }

    private static List<string> RunningNames(Func<Process, string?> nameOf)
    {
        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var windowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Find the visible, unowned windows once rather than walking them all for every process.
        var shown = new HashSet<uint>();
        Native.Win32.EnumWindows((h, _) =>
        {
            if (Native.Win32.IsWindowVisible(h) && Native.Win32.GetWindow(h, 4 /* GW_OWNER */) == IntPtr.Zero
                && Native.Win32.GetWindowThreadProcessId(h, out uint pid) != 0) shown.Add(pid);
            return true;
        }, IntPtr.Zero);
        foreach (var p in Process.GetProcesses())
            using (p)
            {
                try
                {
                    if (p.SessionId == 0 || nameOf(p) is not { Length: > 0 } name) continue;
                    names.Add(name);
                    if (shown.Contains((uint)p.Id)) windowed.Add(name);
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    // A program that closed while the list was read.
                }
            }
        return names.OrderBy(n => !windowed.Contains(n)).ToList();
    }
}
