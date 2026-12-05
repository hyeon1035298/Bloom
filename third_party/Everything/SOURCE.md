# Everything 1.4.1.1032 (x64) by voidtools

Bloom ships this program unmodified as the embedded Everything: a separate process (`-instance Bloom`) that Bloom
starts, stops and asks for file names. It is not Bloom's code and is not under Bloom's MIT license.

| File | From | SHA-256 |
| --- | --- | --- |
| `Everything.exe` | `everything.exe` in https://www.voidtools.com/Everything-1.4.1.1032.x64.zip (zip SHA-256 `698df475ec44e638f66f1b6a32d28fea613cec78d3b6310e6abe53431eeb940c`), renamed from lowercase only | `f191f756996a14a11e5445fa7103d302efd510cf2fbf920e6c0c8ed51d512e36` |
| `License.txt` | the English `License.txt` in https://www.voidtools.com/Everything-1.4.1.1032.x64-Setup.exe (setup SHA-256 `c42efad041d4c0bb4d4ac97ae7cbe89f153ec1fe078772392e749c7f5d5282d3`), the first of the setup's per-language copies, byte for byte | `50fea29fabe12533c4e43407e12f549b8c3a2d250fe13b961623147acb1c25b2` |

- `Everything.exe` is 2,272,424 bytes, Authenticode signed by `voidtools PTY LTD` (DigiCert timestamp), runs as
  invoker. Its bytes are not changed: the signature must stay valid.
- License: MIT (Everything, Copyright (c) 2026 voidtools) and BSD-3-Clause (PCRE, Copyright (c) 1997-2012 University
  of Cambridge), SPDX `MIT AND BSD-3-Clause`. The full text is `License.txt`, kept as the setup holds it (UTF-8 with
  BOM, CRLF), so `.gitattributes` keeps this folder out of line-ending conversion.
- The SHA-256 Bloom checks is `EverythingSetup.ExeSha256` in `src/WinKeyHelper/Shared/EverythingSetup.cs`;
  `tools/package.ps1` reads it there and refuses a build whose copy differs or is not signed by voidtools.
- Updating: download the new zip and setup from voidtools.com into an empty folder, check their signatures, replace
  both files, and change the hash in `EverythingSetup.cs` and this table in the same commit.
