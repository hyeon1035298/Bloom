using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Bloom.Ai;
using Bloom.App;
using Bloom.Core;

namespace Bloom.Ui;

internal sealed partial class Launcher
{
    private string? readingAccount;
    private ActivityPeriod activityPeriod;

    /// The selected account is transient. The regular overview, shortcuts and reminders
    /// remain available, including before an account with usage readings is connected.
    private FrameworkElement UsageBook()
    {
        const string overview = "overview";
        if (readingAccount is null && !UiStyle.Liquid) readingAccount = overview;
        var page = new DockPanel();
        var head = new Border { Margin = new Thickness(UsageDetail.Side, 0, UsageDetail.Side, 0) };
        DockPanel.SetDock(head, Dock.Top);
        var body = new Border();
        page.Children.Add(head);
        page.Children.Add(body);
        UsageSays[] accounts = [];
        // Only the current set of visible readings (at most four). Keep inactive pages
        // detached so they neither take part in layout nor listen for token updates.
        var details = new Dictionary<UsageSays, UsageDetail>();
        var changed = new MotionTrack();
        UsageDetail? detail = null;

        void Read(bool animate)
        {
            changed.Stop();
            body.Opacity = 1;
            insightClock = null;
            var account = accounts.FirstOrDefault(a => a.Id == readingAccount);
            if (account is null)
            {
                detail = null;
                body.Child = InsightOverview();
            }
            else
            {
                bool countTokens = InsightsCountTokens;
                if (!details.TryGetValue(account, out detail) || !detail.TryResume(countTokens, activityPeriod))
                    details[account] = detail = new UsageDetail(account, countTokens, activityPeriod,
                        picked => activityPeriod = picked, () => host.OpenSettings("accounts"));
                body.Child = detail;
            }
            if (animate)
            {
                insightsPage?.ScrollToTop();
                changed.Play(body, 180, t => body.Opacity = .55 + .45 * Motion.Out(t), fade: true);
            }
        }

        void SetAccounts()
        {
            var next = UsageParts.Readings();
            bool same = head.Child is not null && accounts.Select(a => (a.Id, a.Kind, a.Title, a.Logo, a.Letter))
                .SequenceEqual(next.Select(a => (a.Id, a.Kind, a.Title, a.Logo, a.Letter)));
            accounts = next;
            details.Clear();
            if (same)
            {
                if (detail is not null && accounts.FirstOrDefault(a => a.Id == readingAccount) is { } a)
                {
                    detail.RefreshReading(a);
                    details[a] = detail;
                }
                return;
            }
            if (accounts.Length == 0)
            {
                head.Child = null;
                if (detail is not null || body.Child is null) Read(false);
                return;
            }
            if (readingAccount != overview && accounts.All(a => a.Id != readingAccount)) readingAccount = accounts[0].Id;
            var options = new List<(string, string, FrameworkElement?)>
            {
                (overview, Tr("개요", "Overview"), Theme.Glyph('\uE700', 13, Theme.P.TextDim)),
            };
            foreach (var a in accounts) options.Add(("account:" + a.Id, a.Title, UsageParts.Mark(a, 16)));
            var tabs = new Segmented(options, readingAccount == overview ? overview : "account:" + readingAccount, form: SegmentedForm.Chips);
            AutomationProperties.SetName(tabs, Tr("계정 전환", "Switch account"));
            tabs.Picked += id =>
            {
                string key = id == overview ? overview : id["account:".Length..];
                if (key == readingAccount) return;
                readingAccount = key;
                Read(true);
            };
            tabs.TakeKeyboard(arrows: true);
            bool focus = head.IsKeyboardFocusWithin;
            head.Child = tabs;
            if (focus) tabs.FocusChosen();
            Read(false);
        }

        void Updated() => page.Dispatcher.BeginInvoke(() => { if (page.IsLoaded && showInsights) SetAccounts(); });
        SetAccounts();
        page.Loaded += (_, _) => AiUsage.Updated += Updated;
        page.Unloaded += (_, _) =>
        {
            AiUsage.Updated -= Updated;
            changed.Stop();
        };
        return page;
    }
}
