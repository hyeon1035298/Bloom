using System.Windows;
using Bloom.Lab;

namespace Bloom.Ui;

/// What an experiment's screen (LabView) asks of the AI chat window's lab side: the window it lives in, a short notice,
/// saving the session and telling the side list it changed, and opening a file the way the chat's file cards do.
internal interface ILabHost
{
    Window Owner { get; }

    /// A short notice at the foot of the screen (the chat window's toast).
    void Toast(string text);

    /// Saves the session (LabStore.Save) and refreshes its row in the side list (title, status, time).
    void Saved(LabSession session);

    /// The session's screen moved between its start panel and its result (LabView.Started); the window lays it out again
    /// (the kind cards above the start panel go once an experiment has started).
    void Relayout(LabView view);

    /// Opens a file or folder with its default app, as the chat's file cards do.
    void Open(string path);
}
