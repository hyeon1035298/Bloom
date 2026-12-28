using System;
using Bloom.Core;
using Bloom.Lab;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// 디자인 실험실's home blocks (Ui\Lab\LabHomeBlocks.cs): "lab" with a start button per experiment over the latest experiments
/// of every kind; one per kind with its drop row (Ui\Launcher\Launcher.HomeLab.cs takes what is dropped or pasted on it)
/// over that kind's latest experiments. The experiments' names stay English in every language (LabKindText.Name).
internal sealed partial class Engine
{
    private Section LabBlock(HomeWidget w, bool preparing)
    {
        const int count = 5;
        if (LabHomeBlocks.KindOf(w.Key) is { } kind)
        {
            var one = new Section(LabKindText.Name(kind));
            one.Items.Add(new ResultItem
            {
                Id = "lab:drop:" + kind.Key(),
                Kind = ItemKind.Command,
                Title = LabKindText.Inputs(kind),
                Subtitle = Tr("끌어다 놓거나 붙여넣기", "Drop or paste"),
                Tip = Tr("끌어 놓거나 이 줄을 선택하고 Ctrl+V", "Drop here, or select this row and press Ctrl+V"),
                Icon = IconSpec.Of(LabKindText.Glyph(kind)),
                PrimaryLabel = Tr("새 작업", "New job"),
                StayOpen = true, // the chat window takes the launcher's place (Host.SendToLab)
                Data = new LabHomeBlocks.Drop(kind),
                Run = () => host.SendToLab(kind),
            });
            // Reading sessions can also repair an interrupted run on disk. Only do that on an actual opening.
            if (!preparing)
                foreach (var s in LabHomeBlocks.Recent(kind, count, read: !glancing)) one.Items.Add(FromExperiment(s));
            LabRow.Bind(one, 1);
            return one;
        }
        var kinds = Enum.GetValues<LabKind>();
        var lab = new Section(Tr("디자인 실험실", "Design Lab"));
        foreach (var k in kinds)
        {
            var start = k;
            lab.Items.Add(new ResultItem
            {
                Id = "lab:new:" + k.Key(),
                Kind = ItemKind.Command,
                Title = LabKindText.Name(k),
                Tip = LabKindText.About(k),
                Icon = IconSpec.Of(LabKindText.Glyph(k)),
                PrimaryLabel = Tr("새 작업", "New job"),
                StayOpen = true,
                Data = new LabHomeBlocks.Start(k),
                Run = () => host.SendToLab(start),
            });
        }
        if (!preparing)
            foreach (var s in LabHomeBlocks.Recent(null, count, read: !glancing)) lab.Items.Add(FromExperiment(s));
        LabRow.Bind(lab, kinds.Length);
        return lab;
    }

    /// A listed experiment: its name, its kind and when it was made; Enter opens it in the lab as it was left.
    private ResultItem FromExperiment(LabSession s) => new()
    {
        Id = "lab:session:" + s.Id,
        Kind = ItemKind.Command,
        Title = LabHomeBlocks.Title(s),
        Subtitle = LabKindText.Name(s.Kind),
        Accessory = Ago(s.Created),
        Icon = IconSpec.Of(LabKindText.Glyph(s.Kind)),
        PrimaryLabel = Tr("열기", "Open"),
        StayOpen = true,
        Run = () => host.OpenExperiment(s),
    };
}
