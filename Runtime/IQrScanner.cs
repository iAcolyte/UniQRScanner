#nullable enable
using System;
using System.Threading;
using UnityEngine;

namespace UniQRScanner {
    public enum QrScanScope { Any, Text, DeepLink }
    public enum QrScanStatus { Error, Success, Cancelled, PermissionDenied, NotSupported, Busy }
    public enum QrScanHint { None, Searching, Multiple, Mismatch }

    public readonly struct QrScanRequest {
        public QrScanScope Scope { get; }
        public string? Route { get; }
        public string? MismatchHint { get; }

        QrScanRequest(QrScanScope scope, string? route, string? hint) {
            Scope = scope;
            Route = route;
            MismatchHint = hint;
        }

        public static QrScanRequest Any() => default;
        public static QrScanRequest Text() => new QrScanRequest(QrScanScope.Text, null, null);

        public static QrScanRequest DeepLink(string? route = null, string? mismatchHint = null) {
            if (route != null && !QrLinkParser.ValidRoute(route))
                throw new ArgumentException("Expected one route segment.", nameof(route));
            return new QrScanRequest(QrScanScope.DeepLink, route, mismatchHint);
        }
    }

    public readonly struct QrScanResult {
        public QrScanStatus Status { get; }
        public string? Text { get; }
        public QrDeepLink? DeepLink { get; }

        internal QrScanResult(QrScanStatus status, string? text = null, QrDeepLink? link = null) {
            Status = status;
            Text = text;
            DeepLink = link;
        }
    }

    public interface IQrScanner {
        bool IsScanning { get; }
        QrScanHint Hint { get; }
        Awaitable<QrScanResult> ScanAsync(QrScanRequest request = default, CancellationToken cancellationToken = default);
        void Cancel();
    }

    public enum QrFrameState { Pending, Ready, PermissionDenied, NotSupported, Busy, Error }

    public interface IQrFrameSource {
        int Width { get; }
        int Height { get; }
        bool RequestingPermission { get; }
        void StartCapture();
        QrFrameState Read(byte[]? destination);
        void StopCapture();
    }
}
