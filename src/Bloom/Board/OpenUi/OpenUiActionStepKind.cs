namespace Bloom.Board.OpenUi;

/// The kinds of action step (spec/language.md, section 6.3).
internal enum OpenUiActionStepKind
{
    /// @Run(ref): run a mutation or fetch a query again.
    Run,

    /// @ToAssistant(message, context?): a continue_conversation event.
    ToAssistant,

    /// @OpenUrl(url): an open_url event.
    OpenUrl,

    /// @Set($var, value): the value is evaluated when the step runs.
    Set,

    /// @Reset($a, $b, ...): back to the declared defaults.
    Reset,

    /// A custom action from the library's `actions`: an event typed with its name.
    Custom,
}
