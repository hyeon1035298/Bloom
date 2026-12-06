using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Bloom.Lab;

namespace Bloom.Ui;

/// Stands in for a kind whose screen is not built yet: a centred line, nothing to run.
internal sealed class PendingLabView : LabView
{
    public PendingLabView(LabSession session, ILabHost host) : base(session, host)
    {
        Children.Add(new TextBlock
        {
            Text = Tr("이 실험 화면은 아직 없습니다", "This experiment has no screen yet"),
            Foreground = Theme.P.TextDim,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        });
    }

    public override bool Busy => false;

    public override void Stop() { }

    public override Task<string?> FollowUp(string text, IReadOnlyList<string> files, CancellationToken ct) => Task.FromResult<string?>(null);
}
