# OpenUI

Bloom's live cards are written in OpenUI Lang (MIT). Bloom keeps OpenUI's conformance fixtures as they are and runs
them against its own two cores: C# (`src/Bloom/Board/OpenUi`) and the web viewer's JavaScript
(`src/Bloom/Board/WebViewer/src/js/62-openui-core.js`). Everything comes from github.com/thesysdev/openui at commit
`d347e541969ff2757e9f699977e5177bbfa3eb97`; the license text is `License.txt`, the repository's `LICENSE` byte for byte.

| What | In Bloom | From |
| --- | --- | --- |
| Conformance fixtures, OpenUI Lang 1.0 | `third_party/OpenUI/fixtures/1.0/**` | `spec/fixtures/1.0/**`, byte for byte |
| The language rules both cores follow | `src/Bloom/Board/OpenUi/`, `62-openui-core.js` | Bloom's own code, written to `spec/language.md` and `spec/prompt.md` and checked against the fixtures; the structure follows `packages/lang-core` |

- Cases a core does not run are listed with a reason in `src/Bloom/Board/OpenUi/Vectors/skips.json`.
- Bloom ships no OpenUI package and no OpenUI code runs in Bloom or its web viewer; `packages/lang-core`'s telemetry
  is not part of any port.
