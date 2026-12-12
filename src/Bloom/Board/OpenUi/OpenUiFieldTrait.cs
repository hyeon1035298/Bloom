namespace Bloom.Board.OpenUi;

/// How an input component keeps its value: the prop holding its field name, the bindable value prop, an optional
/// default-value prop, and the prop holding its validation rules.
internal sealed record OpenUiFieldTrait(string NameProp, string ValueProp, string? DefaultProp, string RulesProp);
