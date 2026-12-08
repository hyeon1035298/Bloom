# Google Lens request and answer formats

Translation with Google Lens (`src/Bloom/Ocr/GoogleLens/`) sends the translation area's picture to the address Chrome's Lens
overlay uses and reads the answer. Bloom writes and reads the protobuf messages itself; it ships none of the code below,
only follows it.

| Source | What Bloom follows | License |
| --- | --- | --- |
| Chromium `third_party/lens_server_proto` (`https://chromium.googlesource.com/chromium/src/+/main/third_party/lens_server_proto/`) | the messages' field numbers and enums | BSD-3-Clause, Copyright 2024 The Chromium Authors: `chromium.LICENSE.txt` |
| chrome-lens-py by Bropines (`https://github.com/bropines/chrome-lens-py`, commit `3b66d27`, 2026-11-27) | which fields a full-picture translation request sets, the picture's encoding and size rule, the retries, and how the answer's translations map to its paragraphs | MIT, Copyright (c) 2024 Bropines: `chrome-lens-py.LICENSE.txt` |

The request bytes Bloom builds are checked against chrome-lens-py's for the same picture, and Bloom's reading of a real
answer against chrome-lens-py's (`tests/Bloom.Tests/LensTests.cs`, local only).

Google Lens is Google's service. Bloom is not affiliated with Google, and this use is not one Google offers publicly.
