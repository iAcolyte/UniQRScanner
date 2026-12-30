#nullable enable
using System;
using System.Runtime.InteropServices;
using System.Text;

namespace UniQRScanner {
    public enum QrDetection {
        None,
        Single,
        Multiple
    }

    [StructLayout(LayoutKind.Sequential)]
    public readonly struct QrPosition {
        public readonly int X0, Y0, X1, Y1, X2, Y2, X3, Y3;

        public QrPosition Translated(int x, int y) => new QrPosition(this, x, y);

        internal QrPosition(QrPosition value, int x, int y) {
            X0 = value.X0 + x;
            Y0 = value.Y0 + y;
            X1 = value.X1 + x;
            Y1 = value.Y1 + y;
            X2 = value.X2 + x;
            Y2 = value.Y2 + y;
            X3 = value.X3 + x;
            Y3 = value.Y3 + y;
        }
    }

    public sealed class QrDecoder {
        readonly byte[] m_utf8 = new byte[16384];

        [DllImport("UniQRNative", EntryPoint = "uqr_decode_position", CallingConvention = CallingConvention.Cdecl)]
        static extern int DecodeNative([In] byte[] data, int length, int width, int height,
            int stride, [Out] byte[] output, int capacity, out int written, out QrPosition position);

        public QrDetection Decode(byte[] luminance, int width, int height, out string? text, int stride = 0) {
            return Decode(luminance, width, height, out text, out _, stride);
        }

        public QrDetection Decode(byte[] luminance, int width, int height, out string? text, out QrPosition? position, int stride = 0) {
            if (luminance == null) throw new ArgumentNullException(nameof(luminance));
            if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
            if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));
            if (stride == 0) stride = width;
            if (stride < width) throw new ArgumentOutOfRangeException(nameof(stride));
            if ((long)stride * height > luminance.Length)
                throw new ArgumentException("Expected a complete luminance plane.", nameof(luminance));

            lock (m_utf8) {
                int count = DecodeNative(luminance, luminance.Length, width, height, stride,
                    m_utf8, m_utf8.Length, out int written, out var corners);
                if (count < 0 || count > 2 || (uint)written > m_utf8.Length)
                    throw new InvalidOperationException($"UniQRNative decoding failed ({count}).");
                position = count == 1 ? corners : null;
                text = count == 1 ? Encoding.UTF8.GetString(m_utf8, 0, written) : null;
                return (QrDetection)count;
            }
        }
    }
}
