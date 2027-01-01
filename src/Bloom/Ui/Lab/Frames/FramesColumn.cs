using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Bloom.Lab;

namespace Bloom.Ui;

/// Device Frames' left column: the catalog's devices by what they are, each with its small outline; a press puts the
/// capture in one.
internal sealed class FramesColumn
{
    private static readonly (Func<string> Name, DeviceKind[] Kinds)[] Groups =
    [
        (() => Tr("휴대폰", "Phones"), [DeviceKind.Phone]),
        (() => Tr("태블릿", "Tablets"), [DeviceKind.Tablet]),
        (() => Tr("노트북", "Laptops"), [DeviceKind.Laptop]),
        (() => Tr("시계", "Watches"), [DeviceKind.Watch]),
        (() => Tr("화면", "Screens"), [DeviceKind.Monitor, DeviceKind.Browser]),
    ];

    private readonly StudioColumn column = new();
    private readonly Dictionary<string, StudioRow> rows = new(StringComparer.Ordinal);

    public FramesColumn()
    {
        foreach (var (name, kinds) in Groups)
        {
            column.Sub(name());
            foreach (var d in DeviceCatalog.All.Where(d => kinds.Contains(d.Kind)))
            {
                var row = new StudioRow(FramesDeviceIcon.Of(d, Theme.P.TextDim), d.Label);
                row.Picked += () => Picked?.Invoke(d.Id);
                rows[d.Id] = row;
                column.Add(row);
            }
        }
    }

    /// A device was pressed (its id).
    public event Action<string>? Picked;

    public FrameworkElement View => column;

    public void Choose(string device)
    {
        foreach (var (id, row) in rows) row.On = id == device;
    }
}
