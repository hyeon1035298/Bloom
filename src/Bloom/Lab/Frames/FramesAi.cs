using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Bloom.Lab;

/// The two questions the frame experiment puts to the AI: a first draft of the frame for a picture, and a change to a
/// frame already set. Both get one JSON answer (Assets\Lab\frames.md) that FramesAnswer checks against the catalog.
internal static class FramesAi
{
    private const string DevicesMark = "{{devices}}";

    /// The instructions with the catalog's devices listed in.
    public static string Instructions() => LabPrompts.Get("frames").Replace(DevicesMark, DeviceList());

    /// The first draft for `picture` (its size in pixels is told to the AI): (settings, reason, null), (null, null, why not), or all null when stopped.
    /// `step`: the 실험 채팅 step the call shows in.
    public static Task<(FramesSettings? settings, string? reason, string? error)> Draft(string picture, int width, int height, FramesSettings current, LabAiChoice ai, CancellationToken ct, LabStep? step = null) =>
        Ask(picture, $"The picture is {width} x {height} px. Choose the frame. {ReasonLanguage()}", current, ai, step, ct);

    /// The settings after `request` is applied to `current`.
    public static Task<(FramesSettings? settings, string? reason, string? error)> Revise(string picture, string request, FramesSettings current, LabAiChoice ai, CancellationToken ct, LabStep? step = null) =>
        Ask(picture, $"Current settings: {current.ToAnswerJson()}\nRequest: {request}\n{ReasonLanguage()}", current, ai, step, ct);

    private static async Task<(FramesSettings? settings, string? reason, string? error)> Ask(string picture, string text, FramesSettings current, LabAiChoice ai, LabStep? step, CancellationToken ct)
    {
        var (answer, error) = await LabAi.Ask(Instructions(), text, new[] { picture }, ai, ct, step);
        if (answer is null) return (null, null, error);
        return FramesAnswer.Parse(answer, current);
    }

    /// One line per device: "- iphone-17: iPhone 17, 402 x 874".
    private static string DeviceList() => string.Join("\n", DeviceCatalog.All.Select(d =>
        string.Create(CultureInfo.InvariantCulture, $"- {d.Id}: {d.Name}, {d.ScreenWidth:0} x {d.ScreenHeight:0}{(d.CanRotate ? ", can turn" : "")}")));

    private static string ReasonLanguage() => $"Write the reason in {Tr("Korean", "English")}.";
}
