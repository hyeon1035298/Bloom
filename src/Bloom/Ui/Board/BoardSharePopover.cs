using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Shapes;
using System.Windows.Threading;
using Bloom.Board.App;
using Bloom.Board.Host;
using Bloom.Board.WebViewer;
using Bloom.Clip;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui.Board;

/// Floating Share + Waiting Room popover anchored below the [공유] header button.
/// Handles starting/stopping shares (Cloudflare Tunnel / Tailscale Serve / Local only),
/// security options (approval required, optional 4-6 digit PIN, view link review/chat permissions),
/// one-click link copy (never logging keys/tokens), and live Waiting Room approval/revocation.
internal sealed class BoardSharePopover : SmoothBorder, IStyled, IDisposable
{
    private const double PopoverWidth = 340;
    private const double PopoverMaxHeight = 560;
    private const double RowTall = 36, PersonTall = 48, SeatSize = 28;

    /// How far a row's plane reaches past its words.
    private const double RowBleed = 8;

    private readonly BoardUiState state;
    private readonly Func<string>? viewerHtmlProvider;

    private readonly StackPanel body = new() { Margin = new Thickness(16, 6, 16, 16) };
    private readonly Ellipse statusDot;
    private readonly TextBlock headerTitle;

    // Setup controls (preserved across reopens)
    private readonly Segmented transportSwitch;
    private readonly Switch requireApprovalSwitch = new(true);
    private readonly Switch allowEditSwitch = new(true);
    private readonly Switch allowViewReviewSwitch = new(false);
    private readonly Switch allowViewCursorSwitch = new(true);
    private readonly Switch allowViewChatSwitch = new(true);
    private readonly TextBox pinBox;
    private readonly SmoothBorder pinWell;
    private readonly TextBlock errorText;

    // Live feedback state
    private readonly DispatcherTimer copyResetTimer = new() { Interval = TimeSpan.FromMilliseconds(1800) };
    private TextBlock? copiedLabel;
    private string? copiedDefaultText;
    private string? lastError;
    // the last start was refused because cloudflared.exe is not Cloudflare's: lastError comes with a button to get it again
    private bool refetchOffered;
    private SmoothBorder? refetchButton;
    // a share being started (공유 중지 cancels it) and one being stopped
    private CancellationTokenSource? startCts;
    private bool starting;
    private bool stopping;
    private bool startCancelled;
    private bool disposed;

    public BoardSharePopover(BoardUiState state, Func<string>? viewerHtmlProvider)
    {
        ArgumentNullException.ThrowIfNull(state);
        this.state = state;
        this.viewerHtmlProvider = viewerHtmlProvider;

        Width = PopoverWidth;
        MaxHeight = PopoverMaxHeight;
        HorizontalAlignment = HorizontalAlignment.Right;
        VerticalAlignment = VerticalAlignment.Top;
        Margin = new Thickness(0, 8, 12, 0);
        BorderThickness = new Thickness(1);
        Role = () => Radii.Menu;
        Visibility = Visibility.Collapsed;

        transportSwitch = new Segmented(
        [
            ("cloudflare", Tr("Cloudflare 터널", "Cloudflare")),
            ("tailscale", Tr("Tailscale", "Tailscale")),
            ("local", Tr("로컬 전용", "Local")),
        ], "cloudflare");
        transportSwitch.Fill();
        transportSwitch.TakeKeyboard(arrows: true);

        pinBox = BoardPanelKit.TextInput("", multiline: false, mono: true);
        pinBox.MaxLength = 6;
        ClipMarks.Protect(pinBox);
        AutomationProperties.SetName(pinBox, "PIN");
        errorText = BoardPanelKit.Wrapped("", TextSize.Aside, Theme.P.Text);
        errorText.Visibility = Visibility.Collapsed;

        var pinPlaceholder = Theme.T(Tr("선택, 숫자 4~6자리", "Optional, 4 to 6 digits"), 14, Theme.P.TextFaint, Theme.Regular, false);
        pinPlaceholder.IsHitTestVisible = false;
        var pinInner = new Grid();
        pinInner.Children.Add(pinPlaceholder);
        pinInner.Children.Add(pinBox);
        pinWell = BoardPanelKit.Well(pinBox, content: pinInner);
        pinBox.TextChanged += (_, _) =>
        {
            pinPlaceholder.Visibility = pinBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (!string.IsNullOrEmpty(lastError))
            {
                lastError = null;
                refetchOffered = false;
                errorText.Visibility = Visibility.Collapsed;
                if (refetchButton is not null) refetchButton.Visibility = Visibility.Collapsed;
            }
        };

        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var head = new DockPanel { Margin = new Thickness(16, 10, 8, 6) };
        var closeBtn = BoardPanelKit.IconButton(G.Close, Tr("닫기", "Close"), () => state.SetSharePopoverOpen(false));
        DockPanel.SetDock(closeBtn, Dock.Right);
        head.Children.Add(closeBtn);

        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        statusDot = new Ellipse
        {
            Width = 8,
            Height = 8,
            Fill = Theme.P.Accent,
            Margin = new Thickness(0, 0, 7, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed,
        };
        headerTitle = Theme.T(Tr("보드 공유", "Share board"), 14, Theme.P.Text, Theme.Semi);
        titleRow.Children.Add(statusDot);
        titleRow.Children.Add(headerTitle);
        head.Children.Add(titleRow);
        layout.Children.Add(head);

        var scroll = ToolUi.Scroll(body);
        Grid.SetRow(scroll, 1);
        layout.Children.Add(scroll);
        Child = layout;

        copyResetTimer.Tick += (_, _) =>
        {
            copyResetTimer.Stop();
            if (copiedLabel is not null && copiedDefaultText is not null)
                copiedLabel.Text = copiedDefaultText;
            copiedLabel = null;
            copiedDefaultText = null;
        };

        state.UiModeChanged += OnUiModeChanged;
        state.Manager.ShareStatusChanged += OnShareStatusChanged;
        state.Manager.SharePeersChanged += OnSharePeersChanged;

        Restyle();
    }

    public override void Restyle()
    {
        base.Restyle();
        MenuCard.Paint(this);
        LiftMenu();
        transportSwitch.Restyle();
        requireApprovalSwitch.Restyle();
        allowEditSwitch.Restyle();
        allowViewReviewSwitch.Restyle();
        allowViewCursorSwitch.Restyle();
        allowViewChatSwitch.Restyle();
        pinWell.Restyle();
        if (state.SharePopoverOpen) Rebuild();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        copyResetTimer.Stop();
        startCts?.Cancel();
        startCts = null;
        state.UiModeChanged -= OnUiModeChanged;
        state.Manager.ShareStatusChanged -= OnShareStatusChanged;
        state.Manager.SharePeersChanged -= OnSharePeersChanged;
    }

    private void OnUiModeChanged()
    {
        Visibility = state.SharePopoverOpen ? Visibility.Visible : Visibility.Collapsed;
        if (state.SharePopoverOpen) Rebuild();
    }

    private void OnShareStatusChanged(BoardShareStatus status)
    {
        if (disposed || status.BoardId != state.BoardId) return;
        _ = Dispatcher.BeginInvoke(() =>
        {
            if (disposed) return;
            if (status.State == BoardShareState.Failed && !startCancelled) lastError ??= NotStarted; // the start itself may have said more
            if (state.SharePopoverOpen) Rebuild();
        });
    }

    private void OnSharePeersChanged(BoardSharePeers peers)
    {
        if (disposed || peers.BoardId != state.BoardId) return;
        _ = Dispatcher.BeginInvoke(() =>
        {
            if (!disposed && state.SharePopoverOpen) Rebuild();
        });
    }

    private static string NotStarted => Tr("공유를 시작하지 못했습니다. 다시 시도하거나 다른 연결 방식을 고르세요.", "Could not start sharing. Try again or choose another connection.");

    private void Rebuild() => KeptFocus.Through(body, Build);

    private void Build()
    {
        DetachReusableControls();
        body.Children.Clear();

        BoardHostProcess? share = state.Manager.GetShare(state.BoardId);
        if (share is { State: BoardShareState.Starting or BoardShareState.Live or BoardShareState.Stopping })
        {
            BuildLiveView(share);
            return;
        }

        BuildSetupView();
    }

    private void DetachReusableControls()
    {
        Detach(transportSwitch);
        Detach(requireApprovalSwitch);
        Detach(allowEditSwitch);
        Detach(allowViewReviewSwitch);
        Detach(allowViewCursorSwitch);
        Detach(allowViewChatSwitch);
        Detach(pinWell);
        Detach(errorText);
    }

    private static void Detach(FrameworkElement el)
    {
        if (el.Parent is Panel panel) panel.Children.Remove(el);
        else if (el.Parent is Decorator decorator) decorator.Child = null;
    }

    private void BuildSetupView()
    {
        statusDot.Visibility = Visibility.Collapsed;
        headerTitle.Text = Tr("보드 공유", "Share board");

        AddHead(Tr("연결 방식", "Connection"), 0, 8);
        transportSwitch.Margin = new Thickness(0, 0, 0, 12);
        body.Children.Add(transportSwitch);

        body.Children.Add(MakeSwitchRow(Tr("참가 승인 필수", "Require approval"), requireApprovalSwitch));
        body.Children.Add(MakeSwitchRow(Tr("편집 링크 함께 만들기", "Include edit link"), allowEditSwitch));

        AddHead(Tr("보기 링크에서 허용", "Allowed with the view link"), 12, 2);
        body.Children.Add(MakeSwitchRow(Tr("리뷰", "Review"), allowViewReviewSwitch));
        body.Children.Add(MakeSwitchRow(Tr("커서", "Cursor"), allowViewCursorSwitch));
        body.Children.Add(MakeSwitchRow(Tr("채팅", "Chat"), allowViewChatSwitch));

        AddHead(Tr("PIN 설정", "PIN"), 12, 8);
        body.Children.Add(pinWell);

        refetchButton = null;
        if (!string.IsNullOrWhiteSpace(lastError))
        {
            errorText.Text = lastError;
            errorText.Margin = new Thickness(0, 12, 0, 0);
            errorText.Visibility = Visibility.Visible;
            body.Children.Add(errorText);
            if (refetchOffered) refetchButton = Step(Tr("다시 받고 공유 시작", "Download again and share"), RefetchAndShare, ButtonTone.Plain);
        }

        var start = Step(starting ? Tr("공유 시작 중...", "Starting share...") : Tr("공유 시작", "Start sharing"), StartShare);
        if (starting || stopping) BoardPanelKit.SetEnabled(start, false);
        var steps = refetchButton is null ? ActionButton.Line(start) : ActionButton.Line(refetchButton, start);
        steps.Margin = new Thickness(0, 16, 0, 0);
        body.Children.Add(steps);
    }

    private static SmoothBorder Step(string label, Action click, ButtonTone tone = ButtonTone.Accent)
    {
        var button = (InvokeBorder)ActionButton.Step(label, click, tone);
        button.TakeKeyboard();
        return button;
    }

    private void AddHead(string title, double above, double below, string? extra = null)
    {
        var head = BoardPanelKit.Section(title, extra);
        head.Margin = new Thickness(0, above, 0, below);
        body.Children.Add(head);
    }

    private void BuildLiveView(BoardHostProcess share)
    {
        bool live = share.State == BoardShareState.Live;
        statusDot.Visibility = Visibility.Visible;
        statusDot.Fill = live ? Theme.P.Accent : Theme.P.Warn;
        headerTitle.Text = share.State switch
        {
            BoardShareState.Live => Tr("공유 중", "Sharing"),
            BoardShareState.Stopping => Tr("공유 중지 중...", "Stopping share..."),
            _ => Tr("공유 시작 중...", "Starting share..."),
        };

        // the host alone: the address never shows a token or the #k= key
        string originText = share.PublicOrigin is { } origin
            ? origin.GetLeftPart(UriPartial.Authority)
            : Tr("주소를 준비하는 중입니다...", "Preparing address...");
        body.Children.Add(Theme.T(originText, 14, Theme.P.Text));
        var e2eeHint = BoardPanelKit.Wrapped(Tr("종단간 암호화로 보호되며, 키는 링크에만 남습니다", "End-to-end encrypted, and the key stays in the link only"), TextSize.Aside, Theme.P.TextFaint, keepWords: true);
        e2eeHint.Margin = new Thickness(0, 3, 0, 12);
        body.Children.Add(e2eeHint);

        // One-click link copy buttons
        if (live && share.ViewLink is { } viewLink)
        {
            var copyRow = new Grid();
            copyRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            if (share.EditLink is not null)
            {
                copyRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ActionButton.Gap) });
                copyRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            }

            var copyView = MakeCopyButton(Tr("보기 링크 복사", "Copy view link"), viewLink.Web);
            copyRow.Children.Add(copyView);

            if (share.EditLink is { } editLink)
            {
                var copyEdit = MakeCopyButton(Tr("편집 링크 복사", "Copy edit link"), editLink.Web);
                Grid.SetColumn(copyEdit, 2);
                copyRow.Children.Add(copyEdit);
            }

            body.Children.Add(copyRow);
        }

        // Waiting room (Pending) & Approved participants
        IReadOnlyList<WaitingClient> peers = share.Peers;
        List<WaitingClient> pending = peers.Where(p => p.State == AdmissionState.Pending).ToList();
        List<WaitingClient> approved = peers.Where(p => p.State == AdmissionState.Approved).ToList();

        if (pending.Count > 0)
        {
            AddHead(Tr("참가 대기", "Waiting to join"), 16, 2, Count(pending));
            foreach (var p in pending)
            {
                string id = p.ClientId;
                var approve = BoardPanelKit.TextButton(Tr("수락", "Approve"), () => share.ApprovePeer(id), tone: ButtonTone.Accent);
                BoardPanelKit.SetEnabled(approve, p.PinPassed);
                body.Children.Add(MakePersonRow(p, p.PinPassed ? null : Tr("PIN 입력 대기 중", "Waiting for PIN"), approve, BoardPanelKit.TextButton(Tr("거절", "Reject"), () => share.RejectPeer(id))));
            }
        }

        AddHead(Tr("참가자", "Participants"), 16, 2, Count(approved));
        foreach (var p in approved)
        {
            string id = p.ClientId;
            body.Children.Add(MakePersonRow(p, null, BoardPanelKit.TextButton(Tr("연결 끊기", "Revoke"), () => share.RevokePeer(id))));
        }
        if (approved.Count == 0)
            body.Children.Add(BoardPanelKit.Wrapped(Tr("링크를 공유하면 참가자가 여기에 표시됩니다.", "Participants appear here once someone opens the link."), TextSize.Aside, Theme.P.TextFaint, keepWords: true));

        // usable while the share is still starting: that is how a slow start is given up
        var stop = BoardPanelKit.TextButton(Tr("공유 중지", "Stop sharing"), StopShare);
        BoardPanelKit.SetEnabled(stop, !stopping && share.State != BoardShareState.Stopping);
        var steps = ActionButton.Line(stop);
        steps.Margin = new Thickness(0, 16, 0, 0);
        body.Children.Add(steps);

        static string Count(List<WaitingClient> people) => people.Count.ToString(CultureInfo.CurrentCulture);
    }

    private SmoothBorder MakeCopyButton(string label, string secretLink)
    {
        TextBlock? text = null;
        var btn = BoardPanelKit.TextButton(label, Copy);
        btn.Margin = default;
        btn.HorizontalAlignment = HorizontalAlignment.Stretch;
        text = (TextBlock)btn.Child;
        text.HorizontalAlignment = HorizontalAlignment.Center;
        return btn;

        void Copy()
        {
            try
            {
                CopySecret(secretLink);
                if (copiedLabel is not null && copiedDefaultText is not null)
                    copiedLabel.Text = copiedDefaultText;
                copiedLabel = text;
                copiedDefaultText = label;
                text!.Text = Tr("복사됨", "Copied");
                copyResetTimer.Stop();
                copyResetTimer.Start();
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException or InvalidOperationException)
            {
                Log.Error("board copy share link", ex);
            }
        }
    }

    /// The link carries the board's key (#k=): copied marked to stay out of Windows' clipboard history, its cloud
    /// sync and clipboard monitors (Bloom's own history honours the same marks).
    private static void CopySecret(string text) => Clipboard.SetDataObject(ClipMarks.Marked(text), copy: true);

    /// One person: their tile, their name over what they may do (and what they are still to do), and the buttons.
    private static DockPanel MakePersonRow(WaitingClient person, string? still, params SmoothBorder[] actions)
    {
        var row = new DockPanel { Height = PersonTall };
        var seat = BoardAvatar.Of(person.Nick, SeatSize);
        seat.VerticalAlignment = VerticalAlignment.Center;
        seat.Margin = new Thickness(0, 0, 10, 0);
        DockPanel.SetDock(seat, Dock.Left);
        row.Children.Add(seat);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var action in actions)
        {
            action.Margin = new Thickness(ActionButton.Gap, 0, 0, 0);
            buttons.Children.Add(action);
        }
        DockPanel.SetDock(buttons, Dock.Right);
        row.Children.Add(buttons);

        var below = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 1, 0, 0) };
        below.Children.Add(Theme.T(person.Role == ShareRole.Edit ? Tr("편집", "Edit") : Tr("보기", "View"), TextSize.Aside, Theme.P.TextFaint, ellipsis: false));
        if (still is not null)
        {
            var words = Theme.T(still, TextSize.Aside, Theme.P.TextFaint, ellipsis: false);
            words.Margin = new Thickness(8, 0, 0, 0);
            below.Children.Add(words);
        }
        var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        lines.Children.Add(Theme.T(person.Nick, TextSize.Row, Theme.P.Text));
        lines.Children.Add(below);
        row.Children.Add(lines);
        return row;
    }

    private static InvokeBorder MakeSwitchRow(string label, Switch sw)
    {
        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.Children.Add(Theme.T(label, TextSize.Row, Theme.P.Text));
        Grid.SetColumn(sw, 1);
        line.Children.Add(sw);

        InvokeBorder? row = null;
        row = new InvokeBorder(Turn)
        {
            Role = () => Radii.Row,
            Height = RowTall,
            Padding = new Thickness(RowBleed, 0, RowBleed, 0),
            Margin = new Thickness(-RowBleed, 0, -RowBleed, 0),
            Child = line,
            IsOn = () => sw.On,
        };
        AutomationProperties.SetName(row, label);
        row.TakePointer(plane: true);
        row.TakeKeyboard();
        return row;

        void Turn()
        {
            sw.On = !sw.On;
            InvokeBorder.Toggled(row!, sw.On);
        }
    }

    /// Cloudflare's own cloudflared in place of the refused one, then the share.
    private void RefetchAndShare()
    {
        if (starting || stopping || disposed) return;
        try
        {
            new TunnelRunner().Discard();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // still there: the start refuses it again and says so
            Log.Write("[board] cloudflared not removed: " + e.GetType().Name);
        }
        StartShare();
    }

    private async void StartShare()
    {
        if (starting || stopping || disposed) return;

        string rawPin = pinBox.Text.Trim();
        if (rawPin.Length > 0 && !WaitingRoom.IsValidPin(rawPin))
        {
            lastError = Tr("PIN은 숫자 4~6자리로 입력하세요.", "Enter a PIN of 4 to 6 digits.");
            Rebuild();
            return;
        }

        BoardShareTransport transport = transportSwitch.Value switch
        {
            "tailscale" => BoardShareTransport.TailscaleServe,
            "local" => BoardShareTransport.LocalOnly,
            _ => BoardShareTransport.CloudflareTunnel,
        };

        var options = new BoardShareOptions
        {
            Transport = transport,
            RequireApproval = requireApprovalSwitch.On,
            Pin = rawPin.Length > 0 ? rawPin : null,
            AllowEdit = allowEditSwitch.On,
            AllowViewReview = allowViewReviewSwitch.On,
            AllowViewCursor = allowViewCursorSwitch.On,
            AllowViewChat = allowViewChatSwitch.On,
            ViewerHtml = viewerHtmlProvider ?? BoardWebViewerAssets.GetHtml,
        };

        lastError = null;
        refetchOffered = false;
        startCancelled = false;
        starting = true;
        var cts = new CancellationTokenSource();
        startCts = cts;
        CancellationToken token = cts.Token;
        Rebuild();
        try
        {
            var share = await state.Manager.StartShareAsync(state.BoardId, options, token).ConfigureAwait(true);
            // given up just as it came up
            if (token.IsCancellationRequested) await state.Manager.StopShareAsync(state.BoardId, share).ConfigureAwait(true);
        }
        catch (Exception e)
        {
            // Never log share links or secrets; log exception type only
            if (!token.IsCancellationRequested)
            {
                Log.Write("[board] share start failed: " + e.GetType().Name);
                refetchOffered = e is CloudflaredSignatureException;
                lastError = refetchOffered
                    ? Tr("cloudflared 파일의 Cloudflare 서명이 확인되지 않아 실행하지 않았습니다. 다시 받아야 공유할 수 있습니다.", "Could not verify the Cloudflare signature on cloudflared, so it was not run. Download it again to share.")
                    : NotStarted;
            }
        }
        finally
        {
            if (ReferenceEquals(startCts, cts)) startCts = null;
            cts.Dispose();
            starting = false;
            if (!disposed && state.SharePopoverOpen) Rebuild();
        }
    }

    private async void StopShare()
    {
        if (stopping || disposed) return;
        stopping = true;
        if (startCts is { } pending)
        {
            startCancelled = true;
            pending.Cancel();
        }
        Rebuild();
        try
        {
            await state.Manager.StopShareAsync(state.BoardId).ConfigureAwait(true);
        }
        catch (Exception e)
        {
            Log.Write("[board] share stop failed: " + e.GetType().Name);
        }
        finally
        {
            stopping = false;
            if (!disposed && state.SharePopoverOpen) Rebuild();
        }
    }
}
