using System.Windows;
using Bloom.Lab;

namespace Bloom.Ui;

/// What a job's screen (LabView) asks of the AI chat window's lab side: the window it lives in, a short notice, saving
/// the session and telling the lists it changed, the list to pick from, and opening a file the way the chat's file
/// cards do.
internal interface ILabHost
{
    Window Owner { get; }

    /// The window's list to pick from: it takes the keys while it is open.
    PickerMenu Picker { get; }

    /// A short notice at the foot of the screen (the chat window's toast).
    void Toast(string text);

    /// Saves the session (LabStore.Save) and refreshes it in the lists (title, status, picture).
    void Saved(LabSession session);

    /// The session's screen moved between its start and its result (LabView.Started); the page takes its parts in again.
    void Relayout(LabView view);

    /// Opens a file or folder with its default app, as the chat's file cards do.
    void Open(string path);
}
