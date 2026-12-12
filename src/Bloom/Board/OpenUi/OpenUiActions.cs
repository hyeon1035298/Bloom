using System.Collections.Generic;
using System.Text.Json.Nodes;

namespace Bloom.Board.OpenUi;

/// Runs an action plan's steps in order (spec/language.md, section 6.3). @Set and @Reset write the state at once,
/// so a later step's form state sees them; @ToAssistant, @OpenUrl and custom actions become host events. Cards run
/// no tools: @Run of a query does nothing, and @Run of a mutation fails with tool-not-found, which stops the plan.
internal static class OpenUiActions
{
    public static OpenUiTriggerResult Run(OpenUiSession session, IReadOnlyList<OpenUiActionStep> steps, string? formName)
    {
        var writes = new List<OpenUiStateWrite>();
        var events = new List<OpenUiEvent>();
        var errors = new List<OpenUiError>();
        foreach (var step in steps)
        {
            switch (step.Kind)
            {
                case OpenUiActionStepKind.Run:
                    if (step.IsMutation && !session.RunMutation(step.Name!, errors)) return new(writes, events, errors);
                    break;
                case OpenUiActionStepKind.ToAssistant:
                    var context = new JsonObject();
                    if (step.Context is not null) context["context"] = OpenUiJson.ToJson(step.Context);
                    events.Add(new OpenUiEvent(OpenUiEvent.ContinueConversation, step.Message, context, formName, session.FormPayload(formName)));
                    break;
                case OpenUiActionStepKind.OpenUrl:
                    events.Add(new OpenUiEvent(OpenUiEvent.OpenUrl, "", new JsonObject { ["url"] = step.Url }, formName, session.FormPayload(formName)));
                    break;
                case OpenUiActionStepKind.Custom:
                    var ps = new JsonObject();
                    foreach (var (key, value) in step.Params) ps[key] = OpenUiJson.ToJson(value);
                    events.Add(new OpenUiEvent(step.Name!, "", ps, formName, session.FormPayload(formName)));
                    break;
                case OpenUiActionStepKind.Set:
                    var next = session.EvaluateValue(step.Value!);
                    if (session.Write(step.Target!, next, false, errors)) writes.Add(new OpenUiStateWrite(step.Target!, next));
                    break;
                case OpenUiActionStepKind.Reset:
                    foreach (string target in step.Targets)
                    {
                        var fallback = session.Program.StateDefaults.GetValueOrDefault(target) ?? OpenUiValue.Null;
                        if (session.Write(target, fallback, true, errors)) writes.Add(new OpenUiStateWrite(target, fallback));
                    }
                    break;
            }
        }
        return new(writes, events, errors);
    }

    /// The event of a pressable component with no action, when its library sends the label to the assistant.
    public static OpenUiTriggerResult Default(OpenUiSession session, string label, string? formName) =>
        new([], [new OpenUiEvent(OpenUiEvent.ContinueConversation, label, [], formName, session.FormPayload(formName))], []);
}
