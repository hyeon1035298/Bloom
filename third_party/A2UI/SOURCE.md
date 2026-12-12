# A2UI

Bloom's live cards speak the A2UI protocol, version 1.0 (Apache-2.0). Bloom ships A2UI's basic component catalog as it
is, ports a few pieces of the reference implementations to C#, and converts the protocol's conformance tests into test
vectors Bloom runs. Everything comes from github.com/a2ui-project/a2ui at commit
`bca22d08d6370835e4aab877d4ec5d7cd11b4511`; the license text is `License.txt`, the repository's `LICENSE` byte for byte
(its last part is the MIT license of a script under `eval/`, which Bloom does not use). The repository has no NOTICE
file.

| What | In Bloom | From |
| --- | --- | --- |
| The basic catalog, protocol 1.0 | `src/Bloom/Board/A2ui/Catalogs/basic-v1.catalog.json` | `catalogs/basic/v1/catalog.json`, byte for byte |
| The portable regex subset and its safety check | `src/Bloom/Board/A2ui/A2uiRegexGuard.cs` | a C# port of `python/a2ui_core/src/a2ui/core/common/regex_subset.py` |
| The formatString template parser | `src/Bloom/Board/A2ui/A2uiFormatString.cs` | a C# port of `typescript/core/web_core/src/expressions/expression_parser.ts` |
| Message processing, data model, functions, actions | `src/Bloom/Board/A2ui/` (the other files) | Bloom's own code, written to the protocol text in `specification/v1_0` and checked against the vectors in the next row |
| Conformance vectors | `src/Bloom/Board/A2ui/Vectors/*.json` except `bloom-board.json` | `conformance/core/*.yaml`, converted by `tools/a2ui_vectors.py`; cases Bloom does not run are listed with a reason in `skips.json` |

- The vectors keep the cases' names and expectations. The converter only moves test catalogs into one place, reads a
  few pre-1.0 forms as their 1.0 spelling (each such case carries a `readAs` note) and names placeholder catalog ids as
  stand-ins for the basic catalog, as the conformance harness guide allows.
- Bloom's own catalog `bloom-board-v1.catalog.json` follows the shape of the Foundation catalog v0.1
  (`catalogs/foundation/v0_1`) for `aggregate`, without copying its text.
