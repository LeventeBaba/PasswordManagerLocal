using Avalonia.Media.Imaging;
using SkiaSharp;
using ZXing;
using ZXing.QrCode;
using ZXing.QrCode.Internal;

namespace PasswordManagerLocal.Common.Frontend.Services.QrCodes;

internal static class QrCodeBitmapEncoder
{
    public static Bitmap Encode(string payload, int size, int margin)
    {
        var writer = new ZXing.SkiaSharp.BarcodeWriter
        {
            Format = BarcodeFormat.QR_CODE,
            Options = new QrCodeEncodingOptions
            {
                CharacterSet = "UTF-8",
                ErrorCorrection = ErrorCorrectionLevel.M,
                Height = size,
                Margin = margin,
                Width = size
            }
        };

        using var bitmap = writer.Write(payload);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var stream = data.AsStream();
        return new Bitmap(stream);
    }
}
