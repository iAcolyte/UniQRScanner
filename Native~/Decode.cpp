#include "ReadBarcode.h"
#include <cstdint>
#include <cstring>

#ifdef _WIN32
#define UQR_API __declspec(dllexport)
#else
#define UQR_API __attribute__((visibility("default")))
#endif

extern "C" UQR_API int uqr_decode(const uint8_t* data, int length, int width, int height,
                                  int stride, char* output, int capacity, int* written) noexcept
{
    if (!data || !written || !output || width <= 0 || height <= 0 || stride < width ||
        capacity <= 0 || int64_t(stride) * height > length)
        return -1;
    *written = 0;
    try {
        using namespace ZXing;
        static const auto options = ReaderOptions().formats(BarcodeFormat::QRCodeModel2)
            .tryHarder(true).tryDownscale(false).tryInvert(false).maxNumberOfSymbols(2);
        auto codes = ReadBarcodes(ImageView(data, width, height, ImageFormat::Lum, stride), options);
        if (codes.empty()) return 0;
        if (codes.size() > 1) return 2;
        if (!codes.front().isValid()) return 0;
        auto text = codes.front().text(TextMode::Plain);
        if (text.size() > static_cast<size_t>(capacity)) return -2;
        std::memcpy(output, text.data(), text.size());
        *written = static_cast<int>(text.size());
        return 1;
    } catch (...) {
        return -3;
    }
}
