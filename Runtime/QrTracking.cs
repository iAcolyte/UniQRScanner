#nullable enable
using System;
using System.Threading;
using UnityEngine;

namespace UniQRScanner {
    public enum QrTrackingMode { Single, Continuous }
    public enum QrTrackingState { Searching, Tracking, Lost, Multiple, Mismatch, Completed }

    public interface IJitterFilter {
        void Reset();
        void Apply(Pose raw, Vector2 size, double time, out Pose pose, out Vector2 extent);
    }

    public sealed class QrTrackingOptions {
        public IJitterFilter? Filter { get; set; }
        public int TargetFrameRate { get; set; } = 60;
        public float RecognitionDuration { get; set; } = 1.5f;
        public float LostTolerance { get; set; } = .2f;
        public QrTrackingMode Mode { get; set; }
    }

    public readonly struct QrGeometry {
        public readonly Pose Pose;
        public readonly Vector2 Size;
        public readonly Vector3 TopLeft, TopRight, BottomRight, BottomLeft;
        public Vector3 Normal => Pose.rotation * Vector3.back;

        public QrGeometry(Pose pose, Vector2 size, Vector3 topLeft, Vector3 topRight, Vector3 bottomRight, Vector3 bottomLeft) {
            Pose = pose;
            Size = size;
            TopLeft = topLeft;
            TopRight = topRight;
            BottomRight = bottomRight;
            BottomLeft = bottomLeft;
        }
    }

    public readonly struct QrTrackingData {
        public readonly QrTrackingState State;
        public readonly float Progress;
        public readonly double Timestamp;
        public readonly QrPosition? Position;
        public readonly QrGeometry? Geometry;
        public bool HasPose => Geometry.HasValue;
        public Pose Pose => Geometry?.Pose ?? Pose.identity;
        public Vector2 Size => Geometry?.Size ?? Vector2.zero;

        internal QrTrackingData(QrTrackingState state, float progress, double timestamp, QrPosition? position, QrGeometry? geometry) {
            State = state;
            Progress = progress;
            Timestamp = timestamp;
            Position = position;
            Geometry = geometry;
        }
    }

    public interface IQrTrackingScanner : IQrScanner {
        Awaitable<QrScanResult> ScanAsync(QrScanRequest request, QrTrackingOptions options,
            Action<QrTrackingData> onTracking, CancellationToken cancellationToken = default);
    }

    public interface IQrStereoSource : IQrFrameSource {
        byte[]? RightFrame { get; }
        int RightWidth { get; }
        int RightHeight { get; }
        bool TryLocate(QrPosition left, QrPosition right, out QrGeometry geometry);
    }

    internal sealed class QrProgress {
        readonly double m_duration, m_hold;
        readonly bool m_continuous;
        readonly IJitterFilter? m_filter;
        string? m_code;
        double m_elapsed, m_last;
        double? m_lostAt;
        public int Rate { get; }
        public QrGeometry? LastGeometry { get; private set; }

        public QrProgress(QrTrackingOptions options) {
            if (options == null) throw new ArgumentNullException(nameof(options));
            if (options.TargetFrameRate < 1 || !float.IsFinite(options.RecognitionDuration) ||
                options.RecognitionDuration < 0 || !float.IsFinite(options.LostTolerance) || options.LostTolerance < 0 ||
                (options.Mode != QrTrackingMode.Single && options.Mode != QrTrackingMode.Continuous))
                throw new ArgumentOutOfRangeException(nameof(options));
            m_filter = options.Filter;
            Rate = options.TargetFrameRate;
            m_duration = options.RecognitionDuration;
            m_hold = options.LostTolerance;
            m_continuous = options.Mode == QrTrackingMode.Continuous;
        }

        void Reset() {
            m_code = null;
            m_elapsed = 0;
            m_lostAt = null;
            LastGeometry = null;
        }

        public bool Stale(double now) => m_code != null && now - m_last >= Math.Max(.1, 2.0 / Rate);

        public QrTrackingData Step(double now, string? code, QrScanHint hint, QrPosition? position, QrGeometry? geometry) {
            if (hint == QrScanHint.Multiple || hint == QrScanHint.Mismatch) {
                Reset();
                var state = hint == QrScanHint.Multiple ? QrTrackingState.Multiple : QrTrackingState.Mismatch;
                return new QrTrackingData(state, 0, now, null, null);
            }
            if (m_code != null && m_lostAt == null && Stale(now)) m_lostAt = m_last + 1.0 / Rate;
            if (m_lostAt.HasValue) {
                double start = m_lostAt.Value + m_hold;
                if (now > start) {
                    m_elapsed = Math.Max(0, m_elapsed - (now - Math.Max(start, m_last)));
                    if (m_elapsed <= 0) Reset();
                }
            }
            if (code == null) {
                if (m_code == null) return new QrTrackingData(QrTrackingState.Searching, 0, now, null, null);
                m_lostAt ??= now;
                m_last = now;
                return new QrTrackingData(QrTrackingState.Lost, Fraction, now, null, null);
            }
            if (!string.Equals(code, m_code, StringComparison.Ordinal)) {
                Reset();
                m_code = code;
                m_filter?.Reset();
            } else if (!m_lostAt.HasValue) {
                m_elapsed = Math.Min(m_duration, m_elapsed + Math.Max(0, now - m_last));
            }
            m_lostAt = null;
            m_last = now;
            if (geometry is QrGeometry raw && m_filter != null) {
                m_filter.Apply(raw.Pose, raw.Size, now, out var pose, out var size);
                geometry = new QrGeometry(pose, size, raw.TopLeft, raw.TopRight, raw.BottomRight, raw.BottomLeft);
            }
            if (geometry.HasValue) LastGeometry = geometry;
            bool done = !m_continuous && m_elapsed >= m_duration;
            return new QrTrackingData(done ? QrTrackingState.Completed : QrTrackingState.Tracking,
                Fraction, now, position, done ? LastGeometry : geometry);
        }

        float Fraction => m_duration == 0 ? 1f : (float)(m_elapsed / m_duration);
    }
}
