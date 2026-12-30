#nullable enable
using System;
using System.Threading;
using UnityEngine;
using Clock = System.Diagnostics.Stopwatch;

namespace UniQRScanner {
    public sealed class QrScanner : IQrTrackingScanner, IDisposable {
        readonly IQrFrameSource m_camera;
        readonly QrLinkParser? m_parser;
        readonly int m_width, m_height, m_cropWidth, m_cropHeight;
        AwaitableCompletionSource<QrScanResult>? m_completion;
        CancellationToken m_token;
        Worker? m_worker;
        byte[]? m_plane;
        QrScanRequest m_request;
        QrProgress? m_progress;
        Action<QrTrackingData>? m_callback;
        long m_next, m_interval, m_submitted;
        bool m_pumping;
        long m_started;
        bool m_disposed;
        bool m_paused;

        public bool IsScanning => m_completion != null;
        public QrScanHint Hint { get; private set; }
        public int Attempts { get; private set; }
        public double MeanDecodeMs { get; private set; }

        public QrScanner(IQrFrameSource camera, QrLinkParser? parser = null, int cropWidth = 0, int cropHeight = 0) {
            m_camera = camera ?? throw new ArgumentNullException(nameof(camera));
            m_parser = parser;
            m_width = camera.Width;
            m_height = camera.Height;
            m_cropWidth = cropWidth == 0 ? m_width : cropWidth;
            m_cropHeight = cropHeight == 0 ? m_height : cropHeight;
            if (m_cropWidth < 1 || m_cropWidth > m_width || m_cropHeight < 1 || m_cropHeight > m_height ||
                (long)m_width * m_height > int.MaxValue) throw new ArgumentException("Invalid frame or crop size.");
        }

        public Awaitable<QrScanResult> ScanAsync(QrScanRequest request = default, CancellationToken cancellationToken = default) =>
            Start(request, null, null, cancellationToken);

        public Awaitable<QrScanResult> ScanAsync(QrScanRequest request, QrTrackingOptions options,
                Action<QrTrackingData> onTracking, CancellationToken cancellationToken = default) =>
            Start(request, new QrProgress(options), onTracking ?? throw new ArgumentNullException(nameof(onTracking)), cancellationToken);

        Awaitable<QrScanResult> Start(QrScanRequest request, QrProgress? progress,
                Action<QrTrackingData>? callback, CancellationToken cancellationToken) {
            var source = new AwaitableCompletionSource<QrScanResult>();
            var pending = source.Awaitable;
            if (cancellationToken.IsCancellationRequested) source.SetCanceled();
            else if (IsScanning) source.SetResult(new QrScanResult(QrScanStatus.Busy));
            else if (m_disposed || m_paused) source.SetResult(new QrScanResult(QrScanStatus.Cancelled));
            else if (request.Scope == QrScanScope.DeepLink && m_parser == null)
                source.SetResult(new QrScanResult(QrScanStatus.NotSupported));
            else {
                m_completion = source;
                m_token = cancellationToken;
                m_request = request;
                m_progress = progress;
                m_callback = callback;
                m_interval = Math.Max(1L, Clock.Frequency / (progress?.Rate ?? 10));
                m_next = m_started = Clock.GetTimestamp();
                Attempts = 0;
                MeanDecodeMs = 0;
                Hint = QrScanHint.None;
                try {
                    m_camera.StartCapture();
                } catch (Exception) {
                    Finish(new QrScanResult(QrScanStatus.Error));
                }
            }
            return pending;
        }

        public void Tick() {
            var session = m_completion;
            if (session == null || m_pumping) return;
            if (m_token.IsCancellationRequested) { Cancel(); return; }
            if (m_paused) return;
            QrScanResult? result;
            m_pumping = true;
            try {
                result = Pump(session);
            } catch (Exception) {
                result = new QrScanResult(QrScanStatus.Error);
            } finally {
                m_pumping = false;
            }
            if (result.HasValue && session == m_completion) Finish(result.Value);
        }

        QrScanResult? Pump(AwaitableCompletionSource<QrScanResult> session) {
            long now = Clock.GetTimestamp();
            var stereo = m_progress == null ? null : m_camera as IQrStereoSource;
            if (m_worker != null && m_worker.Take()) {
                var worker = m_worker;
                Hint = worker.Hint;
                var result = worker.Result;
                if (result?.Status == QrScanStatus.Success) m_started = now;
                if (result?.Status == QrScanStatus.Error) return result;
                if (m_progress == null) {
                    if (result.HasValue) return result;
                } else {
                    QrGeometry? geometry = null;
                    if (stereo != null && result?.Position is QrPosition left && worker.Right is QrPosition right &&
                        stereo.TryLocate(left, right, out var located)) geometry = located;
                    var data = m_progress.Step((double)m_submitted / Clock.Frequency, result?.Text, Hint, result?.Position, geometry);
                    m_callback!(data);
                    if (session != m_completion) return null;
                    if (data.State == QrTrackingState.Completed && result is QrScanResult match)
                        return new QrScanResult(match.Status, match.Text, match.DeepLink, match.Position, data.Geometry);
                }
            }
            if (Hint == QrScanHint.None && now - m_started >= 10 * Clock.Frequency)
                Hint = QrScanHint.Searching;
            if (m_worker != null && m_worker.Busy) return null;
            bool submit = now >= m_next;
            if (submit) m_plane ??= new byte[m_width * m_height];
            switch (m_camera.Read(submit ? m_plane : null)) {
                case QrFrameState.Pending:
                    double seconds = (double)now / Clock.Frequency;
                    if (submit && m_progress != null && m_progress.Stale(seconds))
                        m_callback!(m_progress.Step(seconds, null, QrScanHint.None, null, null));
                    return null;
                case QrFrameState.Ready:
                    if (submit) {
                        m_worker ??= new Worker(m_plane!, m_width, m_height, m_cropWidth, m_cropHeight, m_request, m_parser);
                        m_submitted = now;
                        m_next = m_next + m_interval <= now ? now + m_interval : m_next + m_interval;
                        m_worker.Submit(stereo);
                    }
                    return null;
                case QrFrameState.PermissionDenied: return new QrScanResult(QrScanStatus.PermissionDenied);
                case QrFrameState.NotSupported: return new QrScanResult(QrScanStatus.NotSupported);
                case QrFrameState.Busy: return new QrScanResult(QrScanStatus.Busy);
                default: return new QrScanResult(QrScanStatus.Error);
            }
        }

        public void SetPaused(bool paused) {
            m_paused = paused;
            if (paused && IsScanning && !m_camera.RequestingPermission) Cancel();
        }

        public void Cancel() => Finish(new QrScanResult(QrScanStatus.Cancelled));

        public void Dispose() {
            m_disposed = true;
            Cancel();
        }

        void Finish(QrScanResult result) {
            var completion = m_completion;
            if (completion == null) return;
            m_progress = null;
            m_callback = null;
            if (m_worker != null) {
                m_worker.Dispose();
                Attempts = m_worker.Attempts;
                MeanDecodeMs = m_worker.MeanMs;
                m_worker = null;
            }
            try {
                m_camera.StopCapture();
            } catch (Exception) {
                result = new QrScanResult(QrScanStatus.Error);
            }
            if (m_plane != null) Array.Clear(m_plane, 0, m_plane.Length);
            bool cancelled = m_token.IsCancellationRequested;
            m_completion = null;
            m_token = default;
            m_request = default;
            Hint = QrScanHint.None;
            if (cancelled) completion.SetCanceled();
            else completion.SetResult(result);
        }

        sealed class Worker : IDisposable {
            readonly int m_width, m_height, m_w, m_h;
            readonly byte[] m_crop;
            readonly QrLinkParser? m_parser;
            readonly QrScanRequest m_request;
            readonly AutoResetEvent m_signal = new AutoResetEvent(false);
            readonly Thread m_thread;
            readonly QrDecoder m_decoder = new QrDecoder();
            volatile bool m_stop;
            long m_ticks;
            string? m_parsedText;
            QrScanResult m_parsedResult;
            bool m_accepted;
            public readonly byte[] Plane;
            byte[]? m_right;
            int m_rightWidth, m_rightHeight;
            public QrPosition? Right { get; private set; }
            public bool Busy { get; private set; }
            volatile bool m_completed;
            public bool Take() {
                if (!m_completed) return false;
                m_completed = false;
                Busy = false;
                return true;
            }
            public volatile QrScanHint Hint;
            public QrScanResult? Result { get; private set; }
            public int Attempts { get; private set; }
            public double MeanMs => m_ticks * 1000.0 / Clock.Frequency / Math.Max(1, Attempts);

            public Worker(byte[] plane, int width, int height, int w, int h, QrScanRequest request, QrLinkParser? parser) {
                m_width = width;
                m_height = height;
                m_w = w;
                m_h = h;
                m_parser = parser;
                m_request = request;
                Plane = plane;
                m_crop = width == w && height == h ? Plane : new byte[w * h];
                m_thread = new Thread(Run) { IsBackground = true, Name = "UniQR.Decode" };
                m_thread.Start();
            }

            public void Submit(IQrStereoSource? stereo) {
                m_right = stereo?.RightFrame;
                if (stereo != null && m_right != null) {
                    m_rightWidth = stereo.RightWidth;
                    m_rightHeight = stereo.RightHeight;
                }
                Busy = true;
                m_signal.Set();
            }

            void Run() {
                try {
                    while (!m_stop) {
                        m_signal.WaitOne();
                        if (m_stop) break;
                        long start = Clock.GetTimestamp();
                        if (m_crop != Plane) {
                            int offset = (m_height - m_h) / 2 * m_width + (m_width - m_w) / 2;
                            for (int y = 0; y < m_h; y++)
                                Buffer.BlockCopy(Plane, offset + y * m_width, m_crop, y * m_w, m_w);
                        }
                        var detection = m_decoder.Decode(m_crop, m_w, m_h, out var text, out var position);
                        Result = null;
                        Right = null;
                        Attempts++;
                        Hint = detection == QrDetection.Multiple ? QrScanHint.Multiple : QrScanHint.None;
                        if (detection == QrDetection.Single) {
                            if (!string.Equals(m_parsedText, text, StringComparison.Ordinal)) {
                                m_parsedText = text;
                                m_parsedResult = new QrScanResult(QrScanStatus.Success, text);
                                m_accepted = m_parser == null || m_parser.TryMatch(m_request, text!, out m_parsedResult);
                            }
                            if (m_accepted) {
                                var corners = new QrPosition(position!.Value, (m_width - m_w) / 2, (m_height - m_h) / 2);
                                Result = new QrScanResult(m_parsedResult.Status, text, m_parsedResult.DeepLink, corners);
                                if (m_right != null && m_decoder.Decode(m_right, m_rightWidth, m_rightHeight, out var other, out var second) ==
                                    QrDetection.Single && other == text) Right = second;
                            } else Hint = QrScanHint.Mismatch;
                        }
                        m_ticks += Clock.GetTimestamp() - start;
                        m_completed = true;
                    }
                } catch (Exception) {
                    Result = new QrScanResult(QrScanStatus.Error);
                    m_completed = true;
                }
            }

            public void Dispose() {
                m_stop = true;
                m_signal.Set();
                m_thread.Join();
                m_signal.Dispose();
            }
        }
    }
}
