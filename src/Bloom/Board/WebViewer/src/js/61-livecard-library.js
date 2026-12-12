// Live cards: Bloom's OpenUI Lang library (Board/OpenUi/Library/bloom-board.library.json, put in by build_viewer.mjs
// as OPENUI_LIBRARY without its prose) and what its custom function does, the same as BloomBoardLibrary (C#) and held
// to the same vectors (Board/OpenUi/Vectors/bloom-board).
const LiveCardLibrary = Object.freeze({
  id: "bloom-board@1.0.0",
  spec: OPENUI_LIBRARY,
  functions: Object.freeze({
    // How many entries of a CheckBoxGroup value (an object of item to boolean) are true; anything else counts 0.
    CountChecked: ({ value }) => (value !== null && typeof value === "object" && !Array.isArray(value)
      ? Object.values(value).filter((v) => v === true).length : 0),
  }),
});
