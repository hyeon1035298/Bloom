using System.Text.Json.Nodes;

namespace Bloom.Board.A2ui;

/// A function a catalog declares: its return type (string, number, boolean, array, object, validationResult, any,
/// void), who may call it (rendererOnly, agentOnly, rendererOrAgent), whether it runs only from a user action, and the
/// schema of its `args` object (null when it takes none).
internal sealed record A2uiFunctionInfo(string Name, string ReturnType, string AllowedCallers, bool RequiresUserActivation, JsonObject? Args)
{
    public bool RendererMayCall => AllowedCallers != "agentOnly";
}
