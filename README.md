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

## Decode a grayscale frame

```csharp
var decoder = new UniQRScanner.QrDecoder();
var detection = decoder.Decode(yPlane, width, height, out var text, rowStride);
```

Reuse one decoder on a worker thread. Supply a byte array with one luminance byte per pixel and at least height × rowStride bytes. Omit rowStride for packed rows. Keep the input stable until the call returns. Results are None, Single or Multiple. Only Single returns text, without trimming or opening links. Detection covers standard QR Model 2. URI policy belongs to the caller. The API does not claim zero native allocations.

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
