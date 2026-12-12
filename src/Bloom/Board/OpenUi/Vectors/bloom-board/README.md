# Bloom vectors for bloom-board@1.0.0

Conformance cases for Bloom's live-card library (`../../Library/bloom-board.library.json`) and Bloom's limits
(`../../OpenUiLimits.cs`), in the format of OpenUI's published fixtures (`third_party/OpenUI/fixtures/1.0`, see its
README): one folder per case, `input.oui` with `expected.json`, or `chunks.json` (streaming), `validation.json`, and
`interactions.json` for level 2. Both cores run them: the C# core (`BoardOpenUiTests`, the `BloomVectors` suite) and
the web viewer's JS core (`WebViewer/verify_openui.mjs`, run by `verify_viewer.mjs`).

The expectations come by hand from OpenUI's `spec/language.md`, with Bloom's limits and library where the spec leaves
a choice, not from the output of either core. A case that disagrees with a core is a bug in the core unless it is
listed below.

## Extension to level 2

`interactions.json` may give `expected.root`: the evaluated tree, in the same summary form as `expected.json`'s
`root`, as it renders after the last interaction. The cases that tick a `CheckBoxGroup` use it to check that a
`Progress` bound to `@CountChecked` follows the state.

## Where Bloom differs from the spec

- **Prototype keys** (`guards/010-proto-object-keys`). The spec (sections 1.3, 1.5 and 3.3) allows `__proto__`,
  `constructor` and `prototype` as ordinary object keys. Live cards never keep them: both cores drop the three keys
  from object literals and from state objects, so reading one gives null. State names such as `$__proto__` are
  ordinary names and work (`guards/007-proto-state-names`).
- **Refused patterns** (`guards/008-validation-pattern-guard`). The spec does not say what a `pattern` rule does with
  a regular expression the safety check refuses (nested quantifiers, overlapping alternation, too long). Bloom does
  not run it and the value fails the rule.
- **Limits** (`guards/*`). Program size, statement, depth, step, node and `@Each` limits are Bloom's own and not in
  the spec; a program past one is refused with `size-limit` or `depth-limit` and renders nothing.
- **Runtime errors of custom functions.** A runtime `runtime-error` for a bad argument of `@CountChecked` names the
  statement the call is written in (`evaluation/003-count-checked-non-objects-runtime`), as the parser's errors for
  literal arguments do (`errors/001-count-checked-literal-non-objects`), also when that statement is only
  referenced from a component written inline in another statement (spec sections 3.6 and 8.3).
