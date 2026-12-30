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

    public sealed class QrDecoder {
        readonly byte[] m_utf8 = new byte[16384];

        [DllImport("UniQRNative", EntryPoint = "uqr_decode", CallingConvention = CallingConvention.Cdecl)]
        static extern int DecodeNative([In] byte[] data, int length, int width, int height,
            int stride, [Out] byte[] output, int capacity, out int written);

        public QrDetection Decode(byte[] luminance, int width, int height, out string? text, int stride = 0) {
            if (luminance == null) throw new ArgumentNullException(nameof(luminance));
            if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
            if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));
            if (stride == 0) stride = width;
            if (stride < width) throw new ArgumentOutOfRangeException(nameof(stride));
            if ((long)stride * height > luminance.Length)
                throw new ArgumentException("Expected a complete luminance plane.", nameof(luminance));

            lock (m_utf8) {
                int count = DecodeNative(luminance, luminance.Length, width, height, stride,
                    m_utf8, m_utf8.Length, out int written);
                if (count < 0 || count > 2 || (uint)written > m_utf8.Length)
                    throw new InvalidOperationException($"UniQRNative decoding failed ({count}).");
                text = count == 1 ? Encoding.UTF8.GetString(m_utf8, 0, written) : null;
                return (QrDetection)count;
            }
        }
    }
}
