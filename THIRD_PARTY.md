# Model and runtime sources

The repository and its generated skill ZIP contain application code and instructions. Model weights, native libraries, third-party applications and sample recordings are excluded. The project's Apache-2.0 license does not grant rights to these separate materials.

| Optional component | Source | Scope |
| --- | --- | --- |
| sherpa-onnx 1.12.20 and the bundled ONNX Runtime DLL | [Windows x64 NuGet package](https://www.nuget.org/packages/org.k2fsa.sherpa.onnx.runtime.win-x64/1.12.20) · [sherpa-onnx license](https://github.com/k2-fsa/sherpa-onnx/blob/master/LICENSE) · [ONNX Runtime license](https://github.com/microsoft/onnxruntime/blob/main/LICENSE) | Native inference runtime |
| Zipformer small streaming CTC Chinese int8, 2025-04-01 | [sherpa-onnx ASR assets](https://github.com/k2-fsa/sherpa-onnx/releases/tag/asr-models) | Chinese transcription |
| Zipformer streaming bilingual zh-en, 2023-02-20 | [Model card and files](https://huggingface.co/csukuangfj/sherpa-onnx-streaming-zipformer-bilingual-zh-en-2023-02-20) | Optional bilingual transcription |
| CAM++ Chinese 16 kHz common | [Speaker model assets](https://github.com/k2-fsa/sherpa-onnx/releases/tag/speaker-recongition-models) · [3D-Speaker project](https://github.com/modelscope/3D-Speaker) | Speaker embeddings |

Check the license of each exact upstream artifact before use or redistribution. A framework license does not necessarily cover every weight file or training dataset. If terms are unclear, obtain permission from its distributor before redistributing it.

The optional Python installer uses public upstream downloads, with no credentials required. It verifies SHA-256 for archives and individual files before writing. The runtime checks its inputs again. If a download fails verification, check upstream changes before replacing any digest.

Windows, .NET Framework, system fonts, Codex CLI and any connected services are supplied separately by the user. Python, PyMuPDF, Node.js, Playwright and Chromium are optional developer tools and are not bundled.
