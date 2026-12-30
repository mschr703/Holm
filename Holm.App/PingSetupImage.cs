// Modified for Holm Local by mschr703 (2026).
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using SkiaSharp;
using WinNotch;
using ZXing;
using ZXing.Common;

namespace Holm.App;

internal static class PingSetupImage
{
    // Only the PNG explicitly chosen in the pairing form. No camera, clipboard scan or background capture.
    internal static PingRegistration? Open(string path)
    {
        using var input = LocalPng.Open(path, out int width, out int height);
        if (input == null || (long)width * height > 12_000_000) return null;
        using var pixels = SKBitmap.Decode(input, new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        if (pixels == null || pixels.RowBytes != 4 * width) return null;
        var bgra = new byte[width * height * 4];
        try
        {
            Marshal.Copy(pixels.GetPixels(), bgra, 0, bgra.Length);
            return PingRegistration.Parse(Decode(bgra, width, height), fromQr: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bgra);
            pixels.Erase(SKColors.Transparent);
        }
    }

    /// <summary>The text of the QR code in the pixels (Bgra), also a light-on-dark or turned one, or null.</summary>
    internal static string? Decode(byte[] bgra, int width, int height)
    {
        var reader = new BarcodeReaderGeneric
        {
            AutoRotate = true,
            Options = new DecodingOptions
            {
                TryHarder = true,
                TryInverted = true,
                PossibleFormats = new List<BarcodeFormat> { BarcodeFormat.QR_CODE },
            },
        };
        var source = new RGBLuminanceSource(bgra, width, height, RGBLuminanceSource.BitmapFormat.BGRA32);
        return reader.Decode(source)?.Text;
    }

}
