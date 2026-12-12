# Material Icons by Google

Live cards draw the A2UI basic catalog's `Icon` names with Material Icons (Apache-2.0), the filled 24 px style. Bloom
keeps only the SVG path data, in one JSON file; the license text is `License.txt`, the repository's `LICENSE` byte for
byte.

| What | In Bloom | From |
| --- | --- | --- |
| 59 icon paths | `src/Bloom/Board/A2ui/Catalogs/icons.json` | `src/<category>/<name>/materialicons/24px.svg` of google/material-design-icons at commit `10ecc14790612ca8fd164e3f4ffe9c16fc50d5b7`, the `d` attributes of each file's drawn paths, joined |

- The JSON keys are the basic catalog's icon names; most are the Material name in camel case (`arrowBack` is
  `arrow_back`). The rest: `favoriteOff` is `favorite_border`, `starOff` is `star_border`, `play` is `play_arrow`,
  `rewind` is `fast_rewind`.
- Every file has the 24 by 24 view box and fills with the nonzero rule; the unfilled bounding boxes some files
  carry are left out, and runs of white space in path data become one space.
