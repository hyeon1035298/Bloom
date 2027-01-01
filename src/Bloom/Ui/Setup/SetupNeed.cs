using System.Windows;
using System.Windows.Controls;
using Bloom.App;

namespace Bloom.Ui;

/// Where a chat needs an AI tool that is not ready on this PC: the tool's own row, so it is installed and signed in to
/// right there. It takes no room while the tool is here, and stays to say so once the row was up.
internal sealed class SetupNeed : Border
{
    /// As wide as the row's words and its button need, in a wide place.
    private const double Widest = 480;

    public SetupNeed(Host host, string kind)
    {
        var setup = host.Setup;
        Visibility = Visibility.Collapsed;
        MaxWidth = Widest;
        Loaded += (_, _) =>
        {
            setup.Changed -= Follow;
            setup.Changed += Follow;
            Follow(setup[kind]);
            _ = setup.DetectAsync(); // it may have come or gone since the last look
        };
        Unloaded += (_, _) => setup.Changed -= Follow;

        void Follow(SetupTool row)
        {
            if (row.Kind != kind || Child is not null || row.State is SetupState.Looking or SetupState.Installed or SetupState.Ready) return;
            Child = new SetupRow(host, setup, kind);
            Visibility = Visibility.Visible;
        }
    }
}
