namespace Bloom.Board.OpenUi;

/// How a pressable component triggers: the prop holding its action, the prop holding its label, and whether it sends
/// its label to the assistant when it has no action (the reference library's Button does).
internal sealed record OpenUiActionTrait(string ActionProp, string LabelProp, bool DefaultToAssistant);
