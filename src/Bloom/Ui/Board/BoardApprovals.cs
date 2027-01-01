using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Bloom.Board.App;
using Bloom.Board.Mcp;

namespace Bloom.Ui.Board;

/// The questions the board MCP needs the user to answer (a large delete, a file of this PC on a shared board), asked
/// over the window that has the board while any board of its manager is shown or kept (BoardOwners).
internal static class BoardApprovals
{
    private static readonly object Gate = new();
    private static readonly HashSet<BoardManager> Registered = [];
    private static readonly Func<BoardDeleteAsk, CancellationToken, Task<bool>> DestructiveApprover = ApproveDestructiveAsync;
    private static readonly Func<string, IReadOnlyList<string>, CancellationToken, Task<bool>> LocalAssetsApprover = ApproveLocalAssetsAsync;

    public static void Register(BoardManager manager)
    {
        lock (Gate)
        {
            if (!Registered.Add(manager)) return;
            manager.McpPolicy.ApproveDestructive = DestructiveApprover;
            manager.McpPolicy.ApproveLocalAssets = LocalAssetsApprover;
        }
    }

    /// The last page of `manager`'s boards is gone.
    public static void Unregister(BoardManager manager)
    {
        lock (Gate)
        {
            if (!Registered.Remove(manager)) return;
            if (ReferenceEquals(manager.McpPolicy.ApproveDestructive, DestructiveApprover))
                manager.McpPolicy.ApproveDestructive = null;
            if (ReferenceEquals(manager.McpPolicy.ApproveLocalAssets, LocalAssetsApprover))
                manager.McpPolicy.ApproveLocalAssets = null;
        }
    }

    private static Task<bool> ApproveDestructiveAsync(BoardDeleteAsk ask, CancellationToken ct)
    {
        if (ct.IsCancellationRequested) return Task.FromResult(false);
        Dispatcher? dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.HasShutdownStarted) return Task.FromResult(false);

        return dispatcher.InvokeAsync(() =>
        {
            string title = ask.DeleteBoard
                ? Tr("보드 삭제 승인", "Approve board deletion")
                : Tr("대량 삭제 승인", "Approve bulk deletion");
            string body = string.IsNullOrWhiteSpace(ask.Reason)
                ? Tr($"AI가 항목 {ask.ItemIds.Count}개를 삭제하려고 합니다.", $"AI wants to delete {ask.ItemIds.Count} items.")
                : ask.Reason;
            return Ask(ask.BoardId, title, body, Tr("삭제 허용", "Allow delete"), ButtonTone.Danger, ct);
        }, DispatcherPriority.Normal, ct).Task;
    }

    private static Task<bool> ApproveLocalAssetsAsync(string boardId, IReadOnlyList<string> assetPaths, CancellationToken ct)
    {
        if (ct.IsCancellationRequested) return Task.FromResult(false);
        Dispatcher? dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.HasShutdownStarted) return Task.FromResult(false);

        return dispatcher.InvokeAsync(() =>
        {
            string names = string.Join(", ", assetPaths.Take(4).Select(Path.GetFileName));
            if (assetPaths.Count > 4) names += Tr($" 외 {assetPaths.Count - 4}개", $" and {assetPaths.Count - 4} more");
            string body = Tr(
                $"AI가 공유 보드에 이 PC의 파일({names})을 추가하려고 합니다. 다른 참가자에게도 보입니다.",
                $"AI wants to add files from this PC ({names}) to this shared board. Everyone on this board can see them.");
            return Ask(boardId, Tr("PC 파일 추가 확인", "Add files from this PC?"), body, Tr("첨부 허용", "Allow upload"), ButtonTone.Accent, ct);
        }, DispatcherPriority.Normal, ct).Task;
    }

    /// Asked on the UI thread. When the call that asks is given up, the question is closed (which answers 취소) and
    /// nothing is allowed.
    private static bool Ask(string boardId, string title, string body, string allow, ButtonTone tone, CancellationToken ct)
    {
        if (ct.IsCancellationRequested) return false;
        // a QA run has no one to answer, and puts nothing on the screen
        if (BoardWindow.OffScreenForQa && ConfirmWindow.QaAnswer is null) return false;

        Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
        // the question about to open is the first one that is not there now
        var already = Application.Current.Windows.OfType<ConfirmWindow>().ToHashSet();
        bool asking = true;
        MessageBoxResult answer;
        using (ct.Register(() => dispatcher.BeginInvoke(() =>
        {
            if (asking) Application.Current?.Windows.OfType<ConfirmWindow>().FirstOrDefault(w => !already.Contains(w))?.Close();
        })))
        {
            try
            {
                answer = ConfirmWindow.Ask(
                    BoardOwners.OwnerFor(boardId),
                    title,
                    body,
                    MessageBoxResult.Cancel,
                    (allow, MessageBoxResult.OK, tone),
                    (Tr("취소", "Cancel"), MessageBoxResult.Cancel, ButtonTone.Plain));
            }
            finally
            {
                asking = false;
            }
        }
        return answer == MessageBoxResult.OK && !ct.IsCancellationRequested;
    }
}
