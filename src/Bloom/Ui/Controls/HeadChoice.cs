using System;

namespace Bloom.Ui;

/// What a block's header lets choose, by the one chosen (Section2.Choice): the token blocks' period. While the home is
/// edited it is the one thing of a header that still takes a press.
internal sealed class HeadChoice(Action open) : InvokeBorder(open);
