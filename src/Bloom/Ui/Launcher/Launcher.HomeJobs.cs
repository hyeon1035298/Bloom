using Bloom.App;

namespace Bloom.Ui;

/// ← → among the jobs of the home's AI 작업 block (Ui\Home\JobRows.cs), whose rows are two in a line where it is wide.
internal sealed partial class Launcher
{
    /// To the job beside the chosen one; false when there is none on that side.
    private bool StepJob(int step)
    {
        int to = sel + step;
        if (Mode != Mode.Root || box.Text.Length > 0 || inStrip || sel < 0 || to < 0 || to >= rows.Count) return false;
        if (rows[sel].Parent is not JobRows jobs || !jobs.Beside(rows[sel], rows[to])) return false;
        Select(to);
        return true;
    }
}
