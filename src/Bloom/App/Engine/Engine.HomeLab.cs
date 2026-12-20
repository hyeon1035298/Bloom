using System;
using Bloom.Core;
using Bloom.Lab;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// 디자인 실험실's home blocks (Ui\Lab\LabHomeBlocks.cs): "lab" with a start card per experiment over the latest experiments
/// of every kind; one per kind with its drop row (Ui\Launcher\Launcher.HomeLab.cs takes what is dropped or pasted on it)
/// over that kind's latest experiments. The experiments' names stay English in every language (LabKindText.Name).
internal sealed partial class Engine
{
    private Section LabBlock(HomeWidget w, bool preparing)
    {
        int count = Home.Count(w);
        if (LabHomeBlocks.KindOf(w.Key) is { } kind)
        {
            var one = new Section(LabKindText.Name(kind));
            one.Items.Add(new ResultItem
            {
                Id = "lab:drop:" + kind.Key(),
                Kind = ItemKind.Command,
                Title = LabKindText.Inputs(kind),
                Subtitle = Tr("끌어 놓거나 이 줄을 선택하고 Ctrl+V", "Drop here, or select this row and press Ctrl+V"),
                Icon = IconSpec.Of(LabKindText.Glyph(kind)),
                PrimaryLabel = Tr("새 실험", "New experiment"),
                StayOpen = true, // the chat window takes the launcher's place (Host.SendToLab)
                Data = new LabHomeBlocks.Drop(kind),
                Run = () => host.SendToLab(kind),
            });
            // Reading sessions can also repair an interrupted run on disk. Only do that on an actual opening.
            if (!preparing)
                foreach (var s in LabHomeBlocks.Recent(kind, count)) one.Items.Add(FromExperiment(s));
            return one;
        }
        var lab = new Section(Tr("디자인 실험실", "Design Lab"));
        foreach (var k in Enum.GetValues<LabKind>())
        {
            var start = k;
            lab.Items.Add(new ResultItem
            {
                Id = "lab:new:" + k.Key(),
                Kind = ItemKind.Command,
                Title = LabKindText.Name(k),
                Subtitle = LabKindText.About(k),
                Icon = IconSpec.Of(LabKindText.Glyph(k)),
                PrimaryLabel = Tr("새 실험", "New experiment"),
                StayOpen = true,
                Data = new LabHomeBlocks.Start(k),
                Run = () => host.SendToLab(start),
            });
        }
        if (!preparing)
            foreach (var s in LabHomeBlocks.Recent(null, count)) lab.Items.Add(FromExperiment(s));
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
