using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Bloom.Ai;
using Bloom.Core;
using Entry = Bloom.Ai.T3Catalog.Entry;

namespace Bloom.Ui;

/// One short-lived picker for both chat windows. Browsing a provider is not a model change. Escape discards the
/// staged choices; Enter, the check button or clicking outside applies them together, with at most one T3 write.
internal sealed partial class T3ModelMenu(T3Chats chats, ChatThread thread, bool quick,
    Func<bool> current, Action<string> note, Action refresh, Action focus, bool handoff = false)
{
    private T3Catalog? matches;
    private Entry? selection;

    private readonly Popup popup = new() { AllowsTransparency = true, StaysOpen = false, PopupAnimation = PopupAnimation.None };
    private readonly TextBox search = new();
    private readonly StackPanel rail = new(), items = new(), foot = new(), options = new(), extra = new();
    private readonly ScrollViewer results = Scroller(), levels = Scroller();
    private readonly DispatcherTimer delay = new() { Interval = TimeSpan.FromMilliseconds(240) };
    private readonly List<Entry> shown = new();
    private readonly List<FrameworkElement> rows = new();
    private string? instance, project, queryPending, displayedProject;
    private string initial = thread.Model, chosen = thread.Model;
    private JsonArray changes = new();
    private int index;
    private bool folders, canceled, restoreFocus, searching, finished, loading;
    private bool Dirty => chosen != initial || localLevel is not null || localFast != initialFast || changes.Count > 0 || project is not null;
    public bool IsOpen => popup.IsOpen;
    public bool Applying { get; private set; }
    public event Action<T3ModelMenu>? Ended;
    internal SmoothBorder? Card { get; private set; }

    public async Task Open(FrameworkElement anchor)
    {
        if (!current() || !anchor.IsLoaded || thread.T3 is { ViewOnly: true } || !Allowed)
        {
            Ended?.Invoke(this);
            return;
        }
        loading = !Local;
        if (Local)
        {
            initial = chosen = AiModels.Normalize(thread.Model);
            initialFast = localFast = LocalFastMode.Current(thread);
        }
        Card = Build();
        MenuCard.Open(Card);
        popup.Child = Card;
        popup.PlacementTarget = anchor;
        popup.Placement = quick ? PlacementMode.Bottom : PlacementMode.Top;
        popup.HorizontalOffset = (quick ? anchor.ActualWidth * Theme.Scale - 546 * Theme.Scale : 0) - MenuCard.Room.Left;
        popup.VerticalOffset = quick ? -MenuCard.Room.Top + 4 : MenuCard.Room.Bottom - 4;
        popup.Closed += Closed;
        anchor.Unloaded += AnchorGone;
        popup.IsOpen = true;
        _ = search.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (IsOpen) Keyboard.Focus(search);
        });

        if (Local) return;
        try
        {
            bool readProject = T3Chats.IsDraft(thread) && thread.T3ProjectKey is null && (quick || chats.ProjectKey(thread) is null);
            var ready = readProject ? chats.EnsureProjects() : Task.FromResult(true);
            var catalog = chats.Capabilities(fresh: true);
            await Task.WhenAll(catalog, chats.ReadChoice(thread), ready);
            if (!IsOpen || canceled) return;
            if (!current() || !Allowed) { Cancel(); return; }
            if (!ready.Result || catalog.Result is null)
            {
                Cancel();
                note(T3Session.UnreachedNote);
                return;
            }
            if (!handoff) chats.SyncDraft(thread);
            await chats.ReadOmittedModel(thread.Model);
            if (!IsOpen || canceled) return;
            if (!current() || !Allowed) { Cancel(); return; }
            displayedProject = chats.ProjectKey(thread);
            initial = chosen = thread.Model;
            loading = false;
            StartBrowsing();
        }
        catch (OperationCanceledException) { Cancel(); }
    }

    private bool Allowed => Local ? thread.T3 is null && !AiModels.IsT3(thread.Model)
        : Settings.Current.T3Link && (thread.T3 is not null || T3Session.On) && chats.Present;

    private void AnchorGone(object sender, RoutedEventArgs e) => Cancel();

    public void Cancel()
    {
        canceled = true;
        popup.IsOpen = false;
        delay.Stop();
    }

    private async void Closed(object? sender, EventArgs e)
    {
        finished = true;
        delay.Stop();
        if (popup.PlacementTarget is FrameworkElement anchor) anchor.Unloaded -= AnchorGone;
        popup.PlacementTarget = null;
        popup.Child = null;
        try { await Finish(); }
        finally { Ended?.Invoke(this); }
    }

    private async Task Finish()
    {
        if (!current() || !Allowed) return;
        if (Local) { FinishLocal(); return; }
        if (!loading && !canceled && Dirty)
        {
            Applying = true;
            try
            {
                bool chooseModel = chosen != initial || changes.Count > 0;
                if (project is not null && (!T3Chats.IsDraft(thread) || project != T3Chats.ScratchKey && !chats.Projects.Exists(p => p.Id == project)))
                    return;
                if (chooseModel)
                {
                    if (selection is not null) chats.Catalog?.Remember(selection);
                    // A refresh may have replaced the catalog between selecting a search result and applying it.
                    await chats.ReadOmittedModel(chosen);
                    if (!current() || !Allowed) return;
                    var (sent, nextTurn) = await chats.Choose(thread, chosen, changes, handoff);
                    if (!current()) return;
                    if (!sent.Ok) { note(T3Chats.ManageNote(sent)); return; }
                    if (nextTurn) note(Tr("다음 답변부터 적용됩니다", "Applies from the next turn"));
                }
                if (project is not null) chats.Pick(thread, project == T3Chats.ScratchKey ? null : project);
            }
            catch (OperationCanceledException) { return; }
            finally { Applying = false; }
        }
        if (quick && !loading && !canceled && T3Chats.IsDraft(thread)) thread.T3ProjectKey ??= displayedProject;
        refresh();
        if (restoreFocus) focus();
    }

    private void Dismiss(bool cancel = false)
    {
        restoreFocus = true;
        canceled = cancel;
        popup.IsOpen = false;
    }

    /// Keystrokes in a popup can arrive via the owner window or the popup's own text box.
    public bool HandleKey(Key key, ModifierKeys modifiers)
    {
        if (!IsOpen) return false;
        if (key == Key.Escape) Dismiss(cancel: true);
        else if (loading) return key == Key.Enter;
        else if (key == Key.Enter)
        {
            if (Keyboard.FocusedElement is FrameworkElement { Tag: Action run }) run();
            else if (folders && rows.Count > 0) PickProject(index);
            else
            {
                if (shown.Count > 0) Select(shown[index]);
                Dismiss();
            }
        }
        else if (key is Key.Up or Key.Down && rows.Count > 0)
        {
            index = (index + (key == Key.Up ? -1 : 1) + rows.Count) % rows.Count;
            PaintCursor();
            PaintOptions();
            rows[index].BringIntoView();
        }
        else if (modifiers == ModifierKeys.Control && key is >= Key.D1 and <= Key.D9)
        {
            int n = key - Key.D1;
            if (n < rows.Count)
            {
                if (folders) PickProject(n);
                else { Select(shown[n]); Dismiss(); }
            }
        }
        else if (modifiers == ModifierKeys.Control && key == Key.M) Dismiss();
        else return false;
        return true;
    }

    private void Select(Entry item)
    {
        if (chosen != IdOf(item))
        {
            changes = new JsonArray();
            localLevel = null;
            localFast = null;
        }
        selection = item;
        chosen = IdOf(item);
        if (instance is not null) instance = item.Provider.Instance;
    }

    private void Change(Entry item, T3Option option, string value)
    {
        if (!option.Values.Contains(value)) return;
        Select(item);
        JsonNode typed = option.Boolean ? JsonValue.Create(value == "true")! : JsonValue.Create(value)!;
        changes = T3Wire.WithOption(changes, option.Id, typed);
        Paint();
    }

    private void PickProject(int at)
    {
        project = (string)rows[at].DataContext;
        folders = false;
        search.Clear();
        Paint();
        Keyboard.Focus(search);
    }

    private void Browse(string? provider)
    {
        instance = provider;
        folders = false;
        search.Clear();
        Filter();
        Keyboard.Focus(search);
    }

    private void Filter()
    {
        delay.Stop();
        queryPending = null;
        matches = null;
        Paint();
        results.ScrollToTop();
        if (!Local && !loading && !folders && instance is not null && search.Text.Trim().Length > 0 &&
            chats.Catalog?.Instance(instance) is { Selectable: true, Omitted: > 0 }) delay.Start();
    }

    private async void SearchMore(object? sender, EventArgs e)
    {
        delay.Stop();
        queryPending = search.Text.Trim();
        if (searching) return;
        searching = true;
        try
        {
            while (!finished && queryPending is { Length: > 0 } query)
            {
                queryPending = null;
                string? provider = instance;
                var catalog = chats.Catalog;
                var found = await chats.Capabilities(search: query);
                if (finished || !current() || folders || provider != instance || search.Text.Trim() != query ||
                    !ReferenceEquals(catalog, chats.Catalog)) continue;
                matches = found;
                Paint();
            }
        }
        catch (OperationCanceledException) { }
        finally { searching = false; }
    }

    private async void Reload()
    {
        if (Local) { RefreshLocal(); return; }
        if (loading) return;
        try
        {
            var catalog = await chats.Capabilities(fresh: true);
            if (finished || !current()) return;
            if (catalog is null) { note(T3Session.UnreachedNote); return; }
            await chats.ReadOmittedModel(initial);
            if (finished || !current() || !ReferenceEquals(catalog, chats.Catalog)) return;
            if (instance is not null && catalog.Instance(instance) is not { Selectable: true })
                instance = catalog.Providers.FirstOrDefault(p => p.Selectable)?.Instance;
            Filter();
        }
        catch (OperationCanceledException) { }
    }
}
