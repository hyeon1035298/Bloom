using System;
using System.Windows.Threading;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// 메모 in the launcher (Mode.Notes): the notes as a list, and the chosen one beside it, written in place (NotePage).
internal sealed partial class Launcher
{
    /// How long the writing rests before the list follows it (the note's title, what comes after it, its place).
    private const int NoteRestMs = 450;

    private NotePage? notePage; // made with the first note shown
    private DispatcherTimer? noteRest;
    private bool notesDue; // the list is to be drawn again

    /// The keyboard is in a note's text: a key held there writes on.
    private bool WritesNote => notePage?.Writes == true;

    private void EnterNotes()
    {
        ShowDetail(null); // what the last view's preview played stops
        Notes.Changed += NotesChanged;
    }

    private void LeaveNotes()
    {
        Notes.Changed -= NotesChanged;
        noteRest?.Stop();
        notesDue = false;
        notePage?.Show(null);
    }

    private void NotesChanged(Note? changed)
    {
        if (!IsShowing) return;
        if (notePage is { Typing: true })
        {
            RestNotes();
            return;
        }
        bool within = notePage?.IsKeyboardFocusWithin == true;
        notePage?.Follow();
        if (within && notePage!.Shown is null) FocusBox(); // it went while the keyboard was in it
        if (notesDue) return;
        // once this turn is over: a note can change while the list is drawn (an empty one left behind goes)
        notesDue = true;
        Dispatcher.BeginInvoke(() =>
        {
            if (notesDue) DrawNotes();
        });
    }

    private void RestNotes()
    {
        if (noteRest is null)
        {
            noteRest = new() { Interval = TimeSpan.FromMilliseconds(NoteRestMs) };
            noteRest.Tick += (_, _) => DrawNotes();
        }
        noteRest.Stop();
        noteRest.Start();
    }

    private void DrawNotes()
    {
        noteRest?.Stop();
        notesDue = false;
        if (IsShowing && Mode == Mode.Notes) Refresh(true);
    }

    /// The row a refresh keeps: the one it was on, or where that note went the one now in its place, but never the line that
    /// would keep a new note.
    private string NoteOrNeighbour(string id)
    {
        var items = sections[0].Items;
        int notes = items.FindLastIndex(i => i.Data is Note) + 1;
        return notes == 0 || items.Exists(i => i.Id == id) ? id : items[Math.Clamp(sel, 0, notes - 1)].Id;
    }

    /// The chosen row's note beside the list: at once where none stands there, else as the selection comes to rest.
    private void RestOnNote(ResultItem? item)
    {
        if (item?.Data is not Note note)
        {
            notePage?.Show(null);
            ShowDetail(item);
            Turn(item is null ? null : preview);
        }
        else if (notePage is { Shown: { } open, IsVisible: true } && open.Id != note.Id) previewRest.Start();
        else PutNote(item);
    }

    private void PutNote(ResultItem item)
    {
        if (item.Data is not Note note) return;
        if (notePage is null)
        {
            previews.Children.Add(notePage = new NotePage(ShowUndo));
            notePage.WritesChanged += () =>
            {
                if (IsShowing && Mode == Mode.Notes) UpdateChrome(); // the footer's keys
            };
        }
        notePage.Show(note);
        Turn(notePage);
    }

    /// The keyboard goes to the chosen note's text. Later than what still gives it to the search line (RunAction).
    internal void WriteNote()
    {
        previewRest.Stop();
        if (Selected is not { } item) return;
        PutNote(item);
        Dispatcher.BeginInvoke(() =>
        {
            if (Mode == Mode.Notes && !actions.IsOpen) notePage?.Write();
        }, DispatcherPriority.Input);
    }

    /// A new note, open to be written; one still empty is the new one.
    internal void NewNote(string text = "")
    {
        if (text.Length > 0 || notePage?.Shown is not { } open || open.Text.Trim().Length > 0)
        {
            if (box.Text.Length > 0) box.Clear();
            RefreshTo(Engine.NoteRow(Notes.New(text)));
            notesDue = false;
        }
        WriteNote();
    }
}
