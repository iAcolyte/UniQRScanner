# UniQRScanner

QR scanning for Unity 6000.3 with a background decoder and pluggable frame sources. The package ships native plugins for Windows x86-64 (Editor and Player) and Android ARM64.

## Installation

In Unity Package Manager, choose **Install package from git URL** and paste the following URL.

```text
https://github.com/iAcolyte/UniQRScanner.git
```

For a local checkout, select the root `package.json` from disk. The package includes compiled decoders for Windows x86-64 and Android ARM64.

For Quest 3 and 3S, install [UniQRScanner.Quest](https://github.com/iAcolyte/UniQRScanner.Quest) after this package.

To pin a revision, append `#` followed by the full commit hash to the Git URL.

## Scan a frame stream

```csharp
using var scanner = new UniQRScanner.QrScanner(source, new UniQRScanner.QrLinkParser("example"));
var result = await scanner.ScanAsync(UniQRScanner.QrScanRequest.DeepLink("operation"), token);
```

The example assumes the host pumps the scanner on the Unity main thread while the request is pending. Supply an exclusive `IQrFrameSource`. Implement nonblocking reads. Copy packed luminance into a non-null destination on Ready. A null destination only polls status and preview. Call `Tick()` every frame, forward pause changes to `SetPaused`, and dispose on teardown.

- `Any()` is the default. It returns the original text and also a parsed link when the configured scheme and version match.
- `Text()` preserves the original string including spaces and leading zeros, even for URLs. It skips parsing.
- `DeepLink(route, mismatchHint)` requires a parser. Both arguments are optional. A mismatch keeps scanning. The UI can display the request's custom hint when `Hint` is `Mismatch`. Multiple codes also keep the request open. Searching appears after ten seconds. There is no overall timeout.
- Call on the Unity main thread. Await each result once. Concurrent requests return `Busy`. An unsupported source or missing required parser returns `NotSupported`. Check for `PermissionDenied` and `Error` before using the payload.
- `Cancel()`, disposing the scanner and pausing capture outside the permission dialog return `Cancelled`. The permission dialog can pause the app temporarily. Token cancellation throws `OperationCanceledException` when processed on the next tick or during teardown.

## Track a code and confirm a scan

`QrScanner` implements `IQrTrackingScanner`, which extends `IQrScanner`. The existing two-argument overload still reads a single matching code immediately at up to 10 attempts per second. The tracking overload reports samples on the thread calling `Tick()`. The callback receives geometry and progress without the payload. Keep the callback short. Geometry is unfiltered by default.

```csharp
var options = new QrTrackingOptions {
    TargetFrameRate = 60,
    RecognitionDuration = 1.5f,
    LostTolerance = 0.2f,
    Filter = new OneEuroFilter(),
    Mode = QrTrackingMode.Single
};
var result = await scanner.ScanAsync(QrScanRequest.Text(), options, data => {
    SetProgress(data.Progress);
    if (data.HasPose) SetTarget(data.Pose, data.Size);
}, token);
```

The example assumes your client supplies `SetProgress` and `SetTarget`. Options are copied at the start of each scan. `TargetFrameRate` is the desired frequency of decoding fresh frames. Capture, pairing, decoding and the host tick rate limit the delivered frequency. A busy worker never queues extra frames.

- `Searching` starts with zero progress. The first matching payload starts `Tracking`. Progress advances using elapsed seconds while the same raw text is present. A duration of zero confirms immediately.
- `Lost` freezes progress for 200 ms by default. It then decreases at the same rate until zero. Reacquiring the same code resumes the remaining progress. A new payload, `Multiple` or `Mismatch` clears the previous progress and geometry.
- In `Single`, `Completed` reports 1. The scanner stops capture and returns the payload with the last valid geometry for that code, if available. A missing pose never blocks confirmation. In `Continuous`, tracking continues at 1 until loss or a change of code. Use `Cancel()` or the cancellation token to end that session.
- `Timestamp` uses monotonic stopwatch seconds sampled at frame submission or loss detection. `Position` contains the current left frame corners in pixels. `Geometry` is optional and contains a pose, size in metres and four 3D corners. Check `HasPose` before using `Pose` or `Size`. The frame source defines the tracking coordinate space.

### Optional smoothing

Omit `Filter` or set it to `null` for raw geometry. Use one filter instance per concurrent scan. The scanner calls `IJitterFilter.Reset()` when a new code starts tracking, including the first match of a new scan. It calls `Apply` once per fresh 3D measurement on the tick thread. The time argument is in monotonic seconds. Both the callback and final result use the filtered pose and size. Image coordinates and triangulated corners remain raw. Filtering leaves payload selection, progress and completion timing unchanged.

`OneEuroFilter` adapts smoothing to motion and additionally limits the displacement to 2 cm and the rotation difference to 8 degrees. It restarts after a gap of 350 ms. By default it smooths along the QR plane normal more strongly. To use camera depth instead, supply a function returning the camera forward vector in tracking space, e.g. `new OneEuroFilter(() => cameraTransform.localRotation * Vector3.forward)` when the parent defines tracking space.

For custom stereo sources implement `IQrStereoSource`. Provide a stable packed right Y plane with its own width and height until the next non-null read. Return null if no matching frame is available. The worker checks that both frames decode to the same raw text before calling `TryLocate` on the main thread. Return false for uncertain geometry.

## Decode a grayscale frame

```csharp
var decoder = new UniQRScanner.QrDecoder();
var detection = decoder.Decode(yPlane, width, height, out var text, rowStride);
```

Reuse one decoder on a worker thread. Supply a byte array with one luminance byte per pixel and at least height × rowStride bytes. Omit rowStride for packed rows. Keep the input stable until the call returns. Results are None, Single or Multiple. Only Single returns text, without trimming or opening links. Detection covers standard QR Model 2. URI policy belongs to the caller. The API does not claim zero native allocations.

## Locate a scanned code

A successful camera scan includes `result.Position` with the four corners in source-frame pixels, even when the scanner decodes a centered crop. The origin is at the top left, with Y increasing downwards. Points 0-3 follow the symbol's top left, top right, bottom right and bottom left in reading orientation. Parser-only results and failed scans have no position. To read corners directly use `decoder.Decode(plane, width, height, out var text, out var position)`. Keep the managed decoder and native plugins at the same revision.

## Rebuild native plugins on Windows

Only native development requires the pinned ZXing-C++ sources. From this repository root run

```powershell
git submodule update --init -- Native~/zxing-cpp
$android = 'C:/Program Files/Unity/Hub/Editor/6000.3.16f1/Editor/Data/PlaybackEngines/AndroidPlayer'
./Native~/Build.ps1 -Target Android -AndroidPlayer $android -BuildRoot C:/Temp/UniQRBuild
./Native~/Build.ps1 -Target Windows -AndroidPlayer $android -BuildRoot C:/Temp/UniQRBuild -Zig C:/Tools/zig/zig.exe
```

Use a build folder outside Assets. The script replaces the corresponding packaged plugin. Close an Editor that has the Windows DLL loaded before replacing it. Builds use the Unity NDK, CMake 3.22.1, Ninja and Zig 0.14.1 for Windows. The submodule is pinned to ZXing-C++ 3.2.3. The nested zint checkout is unnecessary because writing is disabled.

## License

The original code in this repository is licensed under the [MIT License](LICENSE.md).

Copyright (c) 2026 Aleksandr Gorozhankin

ZXing-C++ and other third-party components retain their own licenses. See [Third Party Notices](Third%20Party%20Notices.md).
