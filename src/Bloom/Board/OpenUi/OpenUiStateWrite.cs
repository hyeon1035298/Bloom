namespace Bloom.Board.OpenUi;

/// One state change an action made: the store key (`$name`) and its new value.
internal sealed record OpenUiStateWrite(string Key, OpenUiValue Value);
