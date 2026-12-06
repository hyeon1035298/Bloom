# extract-taste by Julien Thibeaut

Bloom's Lab runs the page-side scripts and the canvas template of extract-taste (MIT, Copyright (c) 2026 Julien Thibeaut).
They are Bloom's code beside the license; the license text is `License.txt`, unchanged.

| What | In Bloom | From |
| --- | --- | --- |
| `settle.js`, `digest.js`, `consent.js`, `hover-targets.js`, `check.js` | `src/Bloom/Lab/Browser/Scripts/` | the in-page scripts of `measure.mjs`, text unchanged apart from a header comment and, in `check.js`, one whitespace regex escape that `measure.mjs` loses inside its template literal |
| `canvas.js`, `index.html` | `src/Bloom/Assets/Lab/taste/` | `canvas/canvas.js` and `canvas/index.html`, byte for byte |
| `site` and `check` steps, the digest text | `src/Bloom/Lab/Browser/SiteMeasure.cs`, `TasteChecker.cs`, `DigestMarkdown.cs` | a C# port of `measure.mjs` (`site`, `check`, `digestMarkdown`) |
