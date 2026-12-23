using System;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PetoDex;

internal static class Portrait
{
    public static bool TryDecode(string? dataUri, out byte[] pixels, out int width, out int height)
    {
        pixels = [];
        width = 0;
        height = 0;
        if (string.IsNullOrWhiteSpace(dataUri))
            return false;

        const string marker = ";base64,";
        var split = dataUri.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (!dataUri.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase) || split < 0)
            return false;

        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(dataUri[(split + marker.Length)..]);
        }
        catch (FormatException)
        {
            return false;
        }

        return TryDecodeBytes(bytes, out pixels, out width, out height);
    }

    public static bool TryDecodeBytes(byte[] bytes, out byte[] pixels, out int width, out int height)
    {
        pixels = [];
        width = 0;
        height = 0;
        if (bytes.Length is < 16 or > 1024 * 1024)
            return false;

        try
        {
            using var stream = new MemoryStream(bytes, writable: false);
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var frame = decoder.Frames[0];
            var converted = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
            width = converted.PixelWidth;
            height = converted.PixelHeight;
            if (width < 2 || height < 2 || width > 1024 || height > 1024)
                return false;

            pixels = new byte[width * height * 4];
            converted.CopyPixels(pixels, width * 4, 0);
            return true;
        }
        catch (Exception)
        {
            pixels = [];
            width = 0;
            height = 0;
            return false;
        }
    }
}
