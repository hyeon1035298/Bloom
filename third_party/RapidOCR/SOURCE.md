# PP-OCRv5 mobile models (PaddleOCR) as converted to ONNX by RapidOCR

Bloom's built-in OCR (`src/Bloom/Ocr/RapidOcr.cs`) runs these models with ONNX Runtime. They are PaddlePaddle's
PaddleOCR PP-OCRv5 mobile models in the ONNX form RapidOCR publishes; Bloom ships them unmodified in `Ocr\` beside
`Bloom.exe`. They are not Bloom's work and are not under Bloom's MIT license. Bloom's C# code follows RapidOCR's
(Python) pre- and post-processing but contains none of its code.

| File | What it reads | SHA-256 |
| --- | --- | --- |
| `ch_PP-OCRv5_det_mobile.onnx` | where the text is (every language) | `4d97c44a20d30a81aad087d6a396b08f786c4635742afc391f6621f5c6ae78ae` |
| `ch_PP-OCRv5_rec_mobile.onnx` | Chinese, Japanese, English | `5825fc7ebf84ae7a412be049820b4d86d77620f204a041697b0494669b1742c5` |
| `korean_PP-OCRv5_rec_mobile.onnx` | Korean, English | `cd6e2ea50f6943ca7271eb8c56a877a5a90720b7047fe9c41a2e541a25773c9b` |
| `latin_PP-OCRv5_rec_mobile.onnx` | languages written in Latin letters | `b20bd37c168a570f583afbc8cd7925603890efbcdc000a59e22c269d160b5f5a` |
| `th_PP-OCRv5_rec_mobile.onnx` | Thai, English | `de541dd83161c241ff426f7ecfd602a0ba77d686cf3ab9a6c255ea82fd08006e` |
| `License.txt` | the Apache License 2.0, as RapidOCR 3.10.1 ships it | `3e0af25fdd06aa9586ae97adb00ea927ebe5a3805ac77d2d3a81ce5f55693333` |

- From: `https://www.modelscope.cn/models/RapidAI/RapidOCR/resolve/v3.10.0/onnx/PP-OCRv5/det/<file>` (the detection
  model) and `.../onnx/PP-OCRv5/rec/<file>` (the recognition ones), the files and hashes RapidOCR 3.10.1's
  `default_models.yaml` names. Each recognition model holds its characters in its ONNX metadata (`character`).
- License: Apache-2.0 (PaddleOCR, Copyright (c) PaddlePaddle Authors; RapidOCR, Copyright (c) 2021 RapidOCR Authors).
  The full text is `License.txt`.
- `tools/package.ps1` refuses a build whose `Ocr\` copies differ from these files or lack one.
- Updating: download the new files from the same place into an empty folder, check them against the hashes RapidOCR's
  `default_models.yaml` gives, replace them here and change this table in the same commit; rerun the OCR bench
  (`--qa-ocr <out.txt> --qa-ocr-sheet <png> <truth.json>`).
