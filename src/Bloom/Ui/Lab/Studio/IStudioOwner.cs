using System.Collections.Generic;
using System.Windows;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// What the lab's page (LabStudio) asks of the window it lies in, besides what a job's screen does: the jobs and what
/// is done with them, the words sent to the AI, and the window's menu.
internal interface IStudioOwner : ILabHost
{
    /// Every job something was put into, newest first.
    IReadOnlyList<LabSession> Jobs { get; }

    /// A job runs, on screen or left running off it.
    bool Runs(LabSession s);

    /// The AI is answering the last words, or the job on screen runs: the send key stops it.
    bool Working { get; }

    /// The AI is answering the last words.
    bool Asking { get; }

    /// What the window adds to a job's own buttons on the top line (보드로 보내기).
    IReadOnlyList<FrameworkElement> MoreTools(LabView v);

    void BackToChats();

    /// A fresh job of the kind (null: the one used last), with `files` put into it, or an address.
    void NewJob(LabKind? kind = null, IReadOnlyList<string>? files = null, string? address = null);

    void OpenJob(LabSession s);

    /// 모두 보기, with its search ready to type in when asked.
    void ShowJobs(bool search = false);

    /// A job's 더보기: 이름 바꾸기, 삭제.
    List<ActionItem> JobActions(LabSession s, FrameworkElement? anchor);

    /// The name typed for a job.
    void Rename(LabSession s, string name);

    void Send(string text);

    void StopWork();

    void PickFiles();

    /// The files waiting for the next words.
    List<string> Waiting { get; }

    PopupMenu Menu { get; }
}
