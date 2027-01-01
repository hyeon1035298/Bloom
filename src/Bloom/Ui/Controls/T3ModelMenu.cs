using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Bloom.Ai;
using Bloom.Core;
using Entry = Bloom.Ai.T3Catalog.Entry;

namespace Bloom.Ui;

/// The one model picker, for quick AI, the chat window and T3에서 이어 하기: the AIs with what is left of each, the
/// models of the one looked at, the thinking levels of the chosen model, and its switches. Looking at another AI is not
/// a change of model. Escape discards the staged choices; Enter, 적용 or clicking outside applies them together, with at
/// most one T3 write. The folder is chosen elsewhere (FolderMenu).
internal sealed partial class T3ModelMenu(T3Chats chats, ChatThread thread, bool quick,
    Func<bool> current, Action<string> note, Action refresh, Action focus, bool handoff = false)
{
    private readonly PickerPopup popup = new(PickerKind.Model);
    private readonly DispatcherTimer delay = new() { Interval = TimeSpan.FromMilliseconds(240) };
    private readonly List<Entry> shown = new();
    private T3Catalog? matches;
    private Entry? selection;
    private string? instance, queryPending, displayedProject;
    private string initial = thread.Model, chosen = thread.Model;
    private JsonArray changes = new();
    private int index;
    private bool canceled, restoreFocus, searching, finished, loading;
    private bool Dirty => chosen != initial || localLevel is not null || localFast != initialFast || changes.Count > 0;
    public bool IsOpen => popup.IsOpen;
    public bool Applying { get; private set; }

    /// The card is gone; the choice may still be on its way to T3 (Applying).
    public event Action? Hidden;

    /// The choice is made or dropped.
    public event Action<T3ModelMenu>? Ended;

    public async Task Open(PickerPlace place)
    {
        if (!current() || !place.Anchor.IsLoaded || thread.T3 is { ViewOnly: true } || !Allowed)
        {
            Ended?.Invoke(this);
            return;
        }
        loading = !Local;
        if (Local) TakeOwn();
        popup.Closed += Closed;
        popup.Open(Build(), place, search.Input);

        if (Local) return;
        ReadUsage();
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

    public void Cancel()
    {
        canceled = true;
        popup.Close();
        delay.Stop();
    }

    private async void Closed()
    {
        finished = true;
        delay.Stop();
        Hidden?.Invoke();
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
                if (selection is not null) chats.Catalog?.Remember(selection);
                // A refresh may have replaced the catalog between selecting a search result and applying it.
                await chats.ReadOmittedModel(chosen);
                if (!current() || !Allowed) return;
                var (sent, nextTurn) = await chats.Choose(thread, chosen, changes, handoff);
                if (!current()) return;
                if (!sent.Ok) { note(T3Chats.ManageNote(sent)); return; }
                if (nextTurn) note(Tr("다음 답변부터 적용됩니다", "Applies from the next turn"));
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
        popup.Close();
    }

    /// Enter and 적용: the model the plane is on, with what was set for it.
    private void Commit()
    {
        if (loading) return;
        if (shown.Count > 0) Select(shown[index]);
        Dismiss();
    }

    /// What the part of the card reached by Tab does when it is run; null while the keyboard is in the search field.
    private static Action? Reached => (Keyboard.FocusedElement as FrameworkElement)?.Tag as Action;

    /// Keystrokes in a popup can arrive via the owner window or the popup's own text box.
    public bool HandleKey(Key key, ModifierKeys modifiers)
    {
        if (!IsOpen) return false;
        if (key == Key.Escape) Dismiss(cancel: true);
        else if (loading) return key == Key.Enter;
        else if (key == Key.Enter)
        {
            if (Reached is { } run && !rows.Exists(r => r.IsKeyboardFocused)) run();
            else Commit();
        }
        else if (key is Key.Up or Key.Down && shown.Count > 0)
        {
            bool reached = Reached is not null;
            index = MenuSelection.Step(index, shown.Count, key == Key.Down);
            Select(shown[index]);
            PaintCursor();
            PaintOptions();
            rows[index].BringIntoView();
            if (reached) rows[index].Focus(); // the keyboard goes on with the plane, so Enter takes the model it lies on
        }
        else if (modifiers == ModifierKeys.Control && key is >= Key.D1 and <= Key.D9)
        {
            int n = key - Key.D1;
            if (n < shown.Count) { Select(shown[n]); Dismiss(); }
        }
        else if (modifiers == ModifierKeys.Control && key == Key.M) Dismiss();
        else if (modifiers == ModifierKeys.Control && key == Key.R) Reload();
        else return false;
        return true;
    }

    /// A row pressed, or its digit: staged until 적용, as its thinking level may be set next.
    private void Stage(Entry item)
    {
        Select(item);
        PaintModels();
        search.Focus();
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
        PaintModels();
        search.Focus(); // the row that had the keyboard was drawn anew
    }

    /// Another AI's models (null: the favorites of every one).
    private void Browse(string? provider)
    {
        instance = provider;
        PaintSources();
        if (search.Text.Length > 0) search.Clear(); // paints the models
        else Filter();
        search.Focus();
    }

    private void Filter()
    {
        delay.Stop();
        queryPending = null;
        matches = null;
        PaintModels();
        results.ScrollToTop();
        if (!Local && !loading && instance is not null && search.Text.Length > 0 &&
            chats.Catalog?.Instance(instance) is { Selectable: true, Omitted: > 0 }) delay.Start();
    }

    private async void SearchMore(object? sender, EventArgs e)
    {
        delay.Stop();
        queryPending = search.Text;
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
                if (finished || !current() || provider != instance || search.Text != query ||
                    !ReferenceEquals(catalog, chats.Catalog)) continue;
                matches = found;
                PaintModels();
            }
        }
        catch (OperationCanceledException) { }
        finally { searching = false; }
    }

    private async void Reload()
    {
        if (Local) { RefreshLocal(); return; }
        if (loading) return;
        ReadUsage();
        try
        {
            var catalog = await chats.Capabilities(fresh: true);
            if (finished || !current()) return;
            if (catalog is null) { note(T3Session.UnreachedNote); return; }
            await chats.ReadOmittedModel(initial);
            if (finished || !current() || !ReferenceEquals(catalog, chats.Catalog)) return;
            if (instance is not null && catalog.Instance(instance) is not { Selectable: true })
                instance = catalog.Providers.FirstOrDefault(p => p.Selectable)?.Instance;
            PaintSources();
            Filter();
        }
        catch (OperationCanceledException) { }
    }

    /// QA: the card as it stands once everything has been read, or with 즐겨찾기 looked at, without its popup.
    internal async Task<SmoothBorder> CardForQa(bool favorites = false)
    {
        if (Local) TakeOwn();
        else left = await PickerUsage.OfT3();
        var card = Build();
        if (favorites) Browse(null);
        return card;
    }

    /// What is left of T3's own accounts comes a moment after the list (its files are read elsewhere).
    private async void ReadUsage()
    {
        var read = await PickerUsage.OfT3();
        if (finished) return;
        left = read;
        PaintSources();
    }
}
