# Embedded CPU-only TensorFlow Lite runtime

Imported on 2026-10-31 from the old project's resolved package cache:

`F:/Projects/AR-PJ/Hollow-Knight/Hollow-Knight/Library/PackageCache/com.github.asus4.tflite@2.16.1`

Upstream: `asus4/tf-lite-unity-sample`, package version **2.16.1**, Apache-2.0; see `LICENSE` and `package.json`.

## Included scope

- Original managed `Runtime` sources and their metadata.
- Original `tensorflow-lite.aar`, including `jni/arm64-v8a/libtensorflowlite_jni.so`, which exports the CPU C API used by the managed wrapper. The wrapper selects `libtensorflowlite_jni` on Android and `libtensorflowlite_c` in the Windows Editor.
- Original Windows x64 C API DLL **for the Unity Editor only**. No Windows player is being delivered.
- Android IL2CPP error-format helper required by the runtime's `ErrorReporter` P/Invoke.

No GPU native plugins, samples, inference shaders, image conversion tools, or `com.github.asus4.tflite.common` package were imported. The independent recognition assembly performs its own small RGB preprocessing and uses the CPU interpreter with two threads. GPU delegate source types remain upstream code but are not supported by this trimmed native distribution.

## Local changes

1. Removed the unused Unity.Mathematics GUID reference from `TensorFlowLite.asmdef`; the included runtime has no Mathematics API use. Kept `allowUnsafeCode` enabled.
2. Changed the Android AAR importer from ARMv7 to ARM64, matching this project's Android target. No abandoned AR dependency was added.
3. Restricted the Windows native DLL importer to Windows Editor; disabled its upstream Linux/macOS/Windows player flags.
4. Supplied `Plugins/tflite_unity_helper.cpp` for the existing `UnityTFLiteStringFormat` entry point, Android ARM64 only. Replaced the old fixed-size `vsprintf` buffer with length-checked `vsnprintf` allocation. The returned allocation follows the runtime's existing string marshaling ownership.

The root project's package manifest and EasyAR package configuration were preserved. Unity resolves this folder as an embedded package; keep the entire folder in source control, rather than relying on the old project's Library cache.

## Model provenance

The actual old model and labels are stored separately in `Assets/StreamingAssets/Classifier`:

- `model_unquant.tflite`: 2,090,732 bytes.
- SHA-256: `ec02f763b0ea90c74d00ad152da7025057a7ffdd644adf47aa05546fa51fa30c`.
- Float32 input `[1,224,224,3]`, Float32 output `[1,3]`.
- Output order: `stone`, `water`, `leaf`.
- Preprocessing preserves the old caller's RGB `/255` and full-image resize; no additional softmax. Camera orientation is corrected before resizing.

Preserving the old caller's normalization does not establish the model's original training normalization or accuracy. Real samples and Android camera alignment require phone acceptance.
