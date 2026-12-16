using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Bloom.Board.App;
using Bloom.Board.Host;
using Bloom.Board.WebViewer;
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

    private readonly BoardUiState state;
    private readonly Func<string>? viewerHtmlProvider;

    private readonly StackPanel body = new() { Margin = new Thickness(14, 12, 14, 14) };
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
    private readonly TextBlock pinPlaceholder;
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
        Role = () => Radii.Menu(12);
        Visibility = Visibility.Collapsed;

        transportSwitch = new Segmented(
        [
            ("cloudflare", Tr("Cloudflare 터널", "Cloudflare")),
            ("tailscale", Tr("Tailscale", "Tailscale")),
            ("local", Tr("로컬 전용", "Local")),
        ], "cloudflare");
        transportSwitch.Fill();

        pinBox = new TextBox
        {
            FontFamily = Theme.Mono,
            FontSize = 12.5,
            Foreground = Theme.P.Text,
            CaretBrush = Theme.P.Accent,
            SelectionBrush = Theme.P.Selection,
            SelectionOpacity = 1,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            MaxLength = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Template = Launcher.BareTextBox(),
        };
        errorText = Theme.T("", 12, Theme.P.Danger, Theme.Medium, false);
        errorText.TextWrapping = TextWrapping.Wrap;
        errorText.Visibility = Visibility.Collapsed;

        pinPlaceholder = Theme.T(Tr("선택, 숫자 4–6자리", "Optional · 4–6 digits"), 12, Theme.P.TextFaint, Theme.Regular, false);
        pinPlaceholder.IsHitTestVisible = false;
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
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1) });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var head = new DockPanel { Margin = new Thickness(14, 10, 8, 10) };
        var closeBtn = ToolUi.Button(G.Close, Tr("닫기", "Close"), () => state.SetSharePopoverOpen(false));
        DockPanel.SetDock(closeBtn, Dock.Right);
        head.Children.Add(closeBtn);

        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        statusDot = new Ellipse
        {
            Width = 8,
            Height = 8,
            Fill = Theme.P.Ok,
            Margin = new Thickness(0, 0, 7, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed,
        };
        headerTitle = Theme.T(Tr("보드 공유", "Share board"), 13, Theme.P.Text, Theme.Semi);
        titleRow.Children.Add(statusDot);
        titleRow.Children.Add(headerTitle);
        head.Children.Add(titleRow);
        layout.Children.Add(head);

        var line = new SmoothBorder { Height = 1, Background = Theme.P.Line };
        Grid.SetRow(line, 1);
        layout.Children.Add(line);

        var scroll = ToolUi.Scroll(body);
        Grid.SetRow(scroll, 2);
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
        if (UiStyle.Dew) LiftDew(DewLook.For(Theme.P.Dark).Menu);
        else LiftMenu();
        transportSwitch.Restyle();
        requireApprovalSwitch.Restyle();
        allowEditSwitch.Restyle();
        allowViewReviewSwitch.Restyle();
        allowViewCursorSwitch.Restyle();
        allowViewChatSwitch.Restyle();
        if (state.SharePopoverOpen) Rebuild();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        copyResetTimer.Stop();
        startCts?.Cancel();
        startCts?.Dispose();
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
            if (status.State == BoardShareState.Failed && !startCancelled && !string.IsNullOrWhiteSpace(status.Error))
                lastError = status.Error;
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

    private void Rebuild()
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
        Detach(pinBox);
        Detach(pinPlaceholder);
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

        var transportLabel = Theme.T(Tr("연결 방식", "Connection"), 11.5, Theme.P.TextFaint, Theme.Semi, false);
        transportLabel.Margin = new Thickness(0, 0, 0, 6);
        body.Children.Add(transportLabel);

        transportSwitch.Margin = new Thickness(0, 0, 0, 12);
        body.Children.Add(transportSwitch);

        var optCard = new SmoothBorder
        {
            Role = () => Radii.Card(10),
            Background = Theme.P.Card,
            BorderBrush = Theme.P.CardLine,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 6, 10, 6),
            Margin = new Thickness(0, 0, 0, 10),
        };
        var optStack = new StackPanel();
        optStack.Children.Add(MakeSwitchRow(Tr("참가 승인 필수", "Require approval"), requireApprovalSwitch));
        optStack.Children.Add(MakeRule());
        optStack.Children.Add(MakeSwitchRow(Tr("편집 링크 함께 만들기", "Include edit link"), allowEditSwitch));
        optStack.Children.Add(MakeRule());
        optStack.Children.Add(MakeSwitchRow(Tr("보기 링크 리뷰 허용", "Allow review on view link"), allowViewReviewSwitch));
        optStack.Children.Add(MakeRule());
        optStack.Children.Add(MakeSwitchRow(Tr("보기 링크 커서 표시 허용", "Allow cursor on view link"), allowViewCursorSwitch));
        optStack.Children.Add(MakeRule());
        optStack.Children.Add(MakeSwitchRow(Tr("보기 링크 채팅 허용", "Allow chat on view link"), allowViewChatSwitch));
        optCard.Child = optStack;
        body.Children.Add(optCard);

        // Optional 4–6 digit PIN
        var pinLabel = Theme.T(Tr("PIN 설정", "PIN"), 11.5, Theme.P.TextFaint, Theme.Semi, false);
        pinLabel.Margin = new Thickness(0, 0, 0, 5);
        body.Children.Add(pinLabel);

        var pinInner = new Grid();
        pinInner.Children.Add(pinPlaceholder);
        pinInner.Children.Add(pinBox);
        var pinWell = new SmoothBorder
        {
            Role = () => Radii.Control(8, 30),
            Height = 30,
            Background = Theme.P.Well,
            Padding = new Thickness(10, 0, 10, 0),
            Margin = new Thickness(0, 0, 0, 10),
            Cursor = Cursors.IBeam,
            Child = pinInner,
        };
        pinWell.MouseLeftButtonDown += (_, _) => pinBox.Focus();
        body.Children.Add(pinWell);

        if (!string.IsNullOrWhiteSpace(lastError))
        {
            errorText.Text = lastError;
            errorText.Margin = new Thickness(0, 0, 0, 10);
            errorText.Visibility = Visibility.Visible;
            body.Children.Add(errorText);
            if (refetchOffered)
            {
                refetchButton = ActionButton.Make(Tr("다시 받고 공유 시작", "Download again and share"), ButtonTone.Plain, RefetchAndShare);
                refetchButton.Margin = new Thickness(0, 0, 0, 10);
                refetchButton.HorizontalAlignment = HorizontalAlignment.Stretch;
                if (refetchButton.Child is FrameworkElement refetchChild) refetchChild.HorizontalAlignment = HorizontalAlignment.Center;
                body.Children.Add(refetchButton);
            }
        }

        bool busy = starting || stopping;
        string startText = starting ? Tr("공유 시작 중...", "Starting share...") : Tr("공유 시작", "Start sharing");
        var startBtn = ActionButton.Make(startText, ButtonTone.Accent, StartShare);
        startBtn.Margin = new Thickness(0);
        startBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
        if (startBtn.Child is FrameworkElement startChild) startChild.HorizontalAlignment = HorizontalAlignment.Center;
        startBtn.IsHitTestVisible = !busy;
        startBtn.Opacity = busy ? 0.65 : 1.0;
        body.Children.Add(startBtn);
    }

    private void BuildLiveView(BoardHostProcess share)
    {
        bool live = share.State == BoardShareState.Live;
        statusDot.Visibility = Visibility.Visible;
        statusDot.Fill = live ? Theme.P.Ok : Theme.P.Warn;
        headerTitle.Text = share.State switch
        {
            BoardShareState.Live => Tr("공유 중", "Sharing"),
            BoardShareState.Stopping => Tr("공유 중지 중...", "Stopping share..."),
            _ => Tr("공유 시작 중...", "Starting share..."),
        };

        // Origin pill (host authority only — never exposes tokens or #k= key)
        var statusCard = new SmoothBorder
        {
            Role = () => Radii.Card(10),
            Background = Theme.P.Card,
            BorderBrush = Theme.P.CardLine,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(0, 0, 0, 10),
        };
        var statusStack = new StackPanel();
        string originText = share.PublicOrigin is { } origin
            ? origin.GetLeftPart(UriPartial.Authority)
            : Tr("주소를 준비하는 중입니다...", "Preparing address...");
        statusStack.Children.Add(Theme.T(originText, 12, Theme.P.Text, Theme.Medium));
        var e2eeHint = Theme.T(Tr("종단간 암호화로 보호되며, 키는 링크에만 남습니다", "End-to-end encrypted · Key stays in link only"), 11, Theme.P.TextFaint, Theme.Regular, false);
        e2eeHint.Margin = new Thickness(0, 3, 0, 0);
        statusStack.Children.Add(e2eeHint);
        statusCard.Child = statusStack;
        body.Children.Add(statusCard);

        // One-click link copy buttons
        if (live && share.ViewLink is { } viewLink)
        {
            var copyRow = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            copyRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            if (share.EditLink is not null)
            {
                copyRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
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
            body.Children.Add(MakeSectionLabel(Tr("승인 대기", "Waiting room"), pending.Count));
            foreach (var p in pending)
                body.Children.Add(MakePendingPeerRow(share, p));
        }

        body.Children.Add(MakeSectionLabel(Tr("참가자", "Participants"), approved.Count));
        if (approved.Count == 0)
        {
            var empty = Theme.T(Tr("링크를 공유하면 참가자가 여기에 표시됩니다.", "Participants appear here once someone opens the link."), 11.5, Theme.P.TextFaint, Theme.Regular, false);
            empty.TextWrapping = TextWrapping.Wrap;
            empty.Margin = new Thickness(2, 2, 2, 12);
            body.Children.Add(empty);
        }
        else
        {
            foreach (var p in approved)
                body.Children.Add(MakeApprovedPeerRow(share, p));
        }

        var stopBtn = ActionButton.Make(Tr("공유 중지", "Stop sharing"), ButtonTone.Danger, StopShare);
        stopBtn.Margin = new Thickness(0, 8, 0, 0);
        stopBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
        if (stopBtn.Child is FrameworkElement stopChild) stopChild.HorizontalAlignment = HorizontalAlignment.Center;
        // usable while the share is still starting: that is how a slow start is given up
        stopBtn.IsHitTestVisible = !stopping && share.State != BoardShareState.Stopping;
        stopBtn.Opacity = stopBtn.IsHitTestVisible ? 1.0 : 0.65;
        body.Children.Add(stopBtn);
    }

    private SmoothBorder MakeCopyButton(string label, string secretLink)
    {
        var text = Theme.Label(label, 12, Theme.P.Text, Theme.Medium, inBorder: true);
        text.HorizontalAlignment = HorizontalAlignment.Center;
        var btn = ButtonLook.Apply(new SmoothBorder
        {
            Role = () => Radii.Control(8, 30),
            Height = 30,
            Padding = new Thickness(10, 0, 10, 0),
            Cursor = Cursors.Hand,
            Child = text,
        });
        btn.MouseLeftButtonUp += (_, e) =>
        {
            try
            {
                CopySecret(secretLink);
                if (copiedLabel is not null && copiedDefaultText is not null)
                    copiedLabel.Text = copiedDefaultText;
                copiedLabel = text;
                copiedDefaultText = label;
                text.Text = Tr("복사됨", "Copied");
                copyResetTimer.Stop();
                copyResetTimer.Start();
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException or InvalidOperationException)
            {
                Log.Error("board copy share link", ex);
            }
            e.Handled = true;
        };
        return btn;
    }

    /// The link carries the board's key (#k=): copied marked to stay out of Windows' clipboard history, its cloud
    /// sync and clipboard monitors (Bloom's own history honours the same marks).
    private static void CopySecret(string text)
    {
        var data = new DataObject();
        data.SetData(DataFormats.UnicodeText, text);
        data.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(new byte[4]));
        data.SetData("CanIncludeInClipboardHistory", new MemoryStream(new byte[4]));
        data.SetData("CanUploadToCloudClipboard", new MemoryStream(new byte[4]));
        Clipboard.SetDataObject(data, copy: true);
    }

    private SmoothBorder MakePendingPeerRow(BoardHostProcess share, WaitingClient peer)
    {
        string clientId = peer.ClientId;
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var topLine = new StackPanel { Orientation = Orientation.Horizontal };
        topLine.Children.Add(Theme.T(peer.Nick, 12.5, Theme.P.Text, Theme.Semi));
        topLine.Children.Add(MakeRoleTag(peer.Role));
        info.Children.Add(topLine);
        if (!peer.PinPassed)
            info.Children.Add(Theme.T(Tr("PIN 입력 대기 중", "Waiting for PIN"), 11, Theme.P.Warn, Theme.Regular, false));
        row.Children.Add(info);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        var approve = MakeSmallButton(Tr("수락", "Approve"), accent: true, () => share.ApprovePeer(clientId));
        approve.IsHitTestVisible = peer.PinPassed;
        approve.Opacity = peer.PinPassed ? 1.0 : 0.4;
        var reject = MakeSmallButton(Tr("거절", "Reject"), accent: false, () => share.RejectPeer(clientId));
        reject.Margin = new Thickness(4, 0, 0, 0);
        actions.Children.Add(approve);
        actions.Children.Add(reject);
        Grid.SetColumn(actions, 1);
        row.Children.Add(actions);

        return new SmoothBorder
        {
            Role = () => Radii.Row(8),
            Background = Theme.P.Card,
            BorderBrush = Theme.P.CardLine,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 7, 8, 7),
            Margin = new Thickness(0, 0, 0, 6),
            Child = row,
        };
    }

    private SmoothBorder MakeApprovedPeerRow(BoardHostProcess share, WaitingClient peer)
    {
        string clientId = peer.ClientId;
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var info = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(Theme.T(peer.Nick, 12.5, Theme.P.Text, Theme.Medium));
        info.Children.Add(MakeRoleTag(peer.Role));
        row.Children.Add(info);

        var revoke = MakeSmallButton(Tr("연결 끊기", "Revoke"), accent: false, () => share.RevokePeer(clientId));
        Grid.SetColumn(revoke, 1);
        row.Children.Add(revoke);

        return new SmoothBorder
        {
            Role = () => Radii.Row(8),
            Background = Theme.P.Card,
            BorderBrush = Theme.P.CardLine,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 6, 8, 6),
            Margin = new Thickness(0, 0, 0, 5),
            Child = row,
        };
    }

    private static SmoothBorder MakeRoleTag(ShareRole role)
    {
        string text = role == ShareRole.Edit ? Tr("편집", "Edit") : Tr("보기", "View");
        return new SmoothBorder
        {
            Role = () => Radii.Control(5, 18),
            Height = 18,
            Padding = new Thickness(6, 0, 6, 0),
            Margin = new Thickness(6, 0, 0, 0),
            Background = role == ShareRole.Edit ? Theme.P.AccentSoft : Theme.P.Well,
            VerticalAlignment = VerticalAlignment.Center,
            Child = Theme.Label(text, 10.5, Theme.P.Text, Theme.Medium, inBorder: true),
        };
    }

    private static SmoothBorder MakeSmallButton(string label, bool accent, Action click)
    {
        var b = new SmoothBorder
        {
            Role = () => Radii.Control(6, 24),
            Height = 24,
            Padding = new Thickness(8, 0, 8, 0),
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
            Child = Theme.Label(label, 11.5, accent ? Theme.P.AccentInk : Theme.P.Text, Theme.Medium, inBorder: true),
        };
        if (accent) b.Background = Theme.P.Accent;
        else ButtonLook.Apply(b);

        b.MouseLeftButtonUp += (_, e) =>
        {
            click();
            e.Handled = true;
        };
        return b;
    }

    private static FrameworkElement MakeSectionLabel(string title, int count)
    {
        var row = new DockPanel { Margin = new Thickness(2, 4, 2, 6) };
        var countText = Theme.T(count.ToString(CultureInfo.InvariantCulture), 11, Theme.P.TextFaint, Theme.Medium, false);
        DockPanel.SetDock(countText, Dock.Right);
        row.Children.Add(countText);
        row.Children.Add(Theme.T(title, 11.5, Theme.P.TextFaint, Theme.Semi, false));
        return row;
    }

    private static Grid MakeSwitchRow(string label, Switch sw)
    {
        var row = new Grid { Height = 30, Background = Brushes.Transparent, Cursor = Cursors.Hand };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        row.Children.Add(Theme.T(label, 12.5, Theme.P.Text, Theme.Regular));
        Grid.SetColumn(sw, 1);
        row.Children.Add(sw);
        row.MouseLeftButtonUp += (_, e) =>
        {
            sw.On = !sw.On;
            e.Handled = true;
        };
        return row;
    }

    private static SmoothBorder MakeRule() => new() { Height = 1, Background = Theme.P.Rule, Margin = new Thickness(0, 2, 0, 2) };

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
            lastError = Tr("PIN은 숫자 4–6자리만 가능합니다.", "Enter a 4–6 digit numeric PIN.");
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
            await state.Manager.StartShareAsync(state.BoardId, options, token).ConfigureAwait(true);
            // given up just as it came up
            if (token.IsCancellationRequested) await state.Manager.StopShareAsync(state.BoardId).ConfigureAwait(true);
        }
        catch (Exception e)
        {
            // Never log share links or secrets; log exception type only
            Log.Write("[board] share start failed: " + e.GetType().Name);
            if (!token.IsCancellationRequested)
            {
                refetchOffered = e is CloudflaredSignatureException;
                lastError = refetchOffered
                    ? Tr("cloudflared 파일의 Cloudflare 서명이 확인되지 않아 실행하지 않았습니다. 다시 받아야 공유할 수 있습니다.", "Could not verify the Cloudflare signature on cloudflared, so it was not run. Download it again to share.")
                    : Tr("보드 공유를 시작하지 못했습니다. 연결 방식 확인이 필요합니다.", "Could not start sharing. Check your connection option.");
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
