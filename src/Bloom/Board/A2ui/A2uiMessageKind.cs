namespace Bloom.Board.A2ui;

/// The agent-to-renderer messages of protocol 1.0.
internal enum A2uiMessageKind
{
    CreateSurface,
    UpdateComponents,
    UpdateDataModel,
    DeleteSurface,

    /// Answered with an error: this renderer runs no function an agent asks for.
    CallRendererFunction,

    /// Answered with an error: this renderer never calls an agent function, so no response belongs to it.
    AgentFunctionResponse,
}
