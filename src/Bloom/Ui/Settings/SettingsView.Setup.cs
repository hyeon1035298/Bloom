using System.Collections.Generic;
using System.Windows;
using Bloom.App;

namespace Bloom.Ui;

/// The AI tools' lines, the first setup's rows on lines of the settings: all three in 설정 › AI 계정, and in 설정 › AI 채팅
/// the one an AI picked there still needs.
internal sealed partial class SettingsView
{
    private readonly Dictionary<string, string?> toolPaths = []; // where each tool was when it was last looked for, by kind

    private void SetupGroup(string filter)
    {
        Header(Tr("AI 도구", "AI Tools"));
        foreach (string kind in new[] { "claude", "chatgpt", "omp" }) SetupLine(kind, filter);
    }

    private void SetupLine(string kind, string filter)
    {
        SetupRow? row = null;
        string name = new SetupTool(kind).Name;
        var line = Place(Tr($"{name} 설치와 로그인", $"Install {name} and Sign In"), SetupRow.Use(kind), () =>
        {
            var r = Blank();
            r.Add(row = new SetupRow(host, host.Setup, kind, SetupPlace.Line), new GridLength(1, GridUnitType.Star));
            return r;
        }, () => row?.Act(), null, filter);
        // a download starts by its button or by Enter, not by a click somewhere on its line
        if (line is not null && row is not null) line.Clicked = () => Select(line);
    }

    /// `path`: where the tool was found, null when it is not on this PC. One that is here counts as well while it waits for
    /// a sign-in or another try.
    private bool Unfinished(string kind, string? path) =>
        collected is null && (path is null || host.Setup[kind].State is not (SetupState.Looking or SetupState.Installed or SetupState.Ready));

    /// A tool came or went: the lines that depend on it are built again. How far an installation is, its row shows itself.
    private void OnSetup(SetupTool row)
    {
        if (row.Busy) return;
        bool moved = toolPaths.TryGetValue(row.Kind, out string? was) && was != row.Path;
        toolPaths[row.Kind] = row.Path;
        if (!moved) return;
        ForgetPrograms();
        Follow(() => current is "ai" or "accounts" || lastFilter.Length > 0, true);
    }
}
