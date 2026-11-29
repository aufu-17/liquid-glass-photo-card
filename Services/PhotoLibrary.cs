using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DesktopImageDisplay.Services;

/// <summary>
/// Scans the photo folder and decodes images without locking the source files.
/// </summary>
public sealed class PhotoLibrary
{
    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".jfif", ".png", ".bmp", ".gif", ".tif", ".tiff",
        ".webp", ".avif", ".heic", ".heif"
    };

    public PhotoLibrary(string folder)
    {
        Folder = folder;
    }

    public string Folder { get; }

    public IReadOnlyList<string> Scan()
    {
        if (!Directory.Exists(Folder))
        {
            return Array.Empty<string>();
        }

        try
        {
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = true,
                ReturnSpecialDirectories = false,
                AttributesToSkip = FileAttributes.System
            };

            var files = Directory.EnumerateFiles(Folder, "*", options)
                .Where(IsSupported)
                .ToList();

            files.Sort(StringComparer.CurrentCultureIgnoreCase);
            return files;
        }
        catch (Exception ex)
        {
            Logger.Error($"Could not scan photo folder: {Folder}", ex);
            return Array.Empty<string>();
        }
    }

    public static bool IsSupported(string path)
    {
        return SupportedExtensions.Contains(Path.GetExtension(path));
    }

    /// <summary>Loads and freezes a decoded bitmap, ready to be used from any thread.</summary>
    public static BitmapSource LoadBitmap(string path, int maxDecodeWidth)
    {
        using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete,
            bufferSize: 64 * 1024,
            FileOptions.SequentialScan);

        var orientation = ReadJpegOrientation(stream);
        stream.Position = 0;

        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.CreateOptions = BitmapCreateOptions.PreservePixelFormat;
        image.StreamSource = stream;
        if (maxDecodeWidth > 0)
        {
            image.DecodePixelWidth = maxDecodeWidth;
        }
        image.EndInit();
        image.Freeze();

        var oriented = ApplyOrientation(image, orientation);
        return TrimUniformDarkBars(oriented);
    }

    /// <summary>
    /// Removes baked-in black letterbox/pillarbox bars. Photos with a genuinely
    /// dark background are left alone unless the bar is clearly defined and the
    /// first content row/column is much brighter.
    /// </summary>
    private static BitmapSource TrimUniformDarkBars(BitmapSource source)
    {
        if (source.PixelWidth < 160 || source.PixelHeight < 160)
        {
            return source;
        }

        try
        {
            const int sampleWidth = 160;
            var scale = Math.Min(1.0, sampleWidth / (double)source.PixelWidth);
            var sampleW = Math.Max(24, (int)Math.Round(source.PixelWidth * scale));
            var sampleH = Math.Max(24, (int)Math.Round(source.PixelHeight * scale));
            var scaled = new TransformedBitmap(source, new ScaleTransform(scale, scale));
            var converted = new FormatConvertedBitmap(scaled, PixelFormats.Bgra32, null, 0);
            var stride = sampleW * 4;
            var pixels = new byte[stride * sampleH];
            converted.CopyPixels(pixels, stride, 0);

            var overallSum = 0.0;
            for (var y = 0; y < sampleH; y++)
            {
                overallSum += RowStats(pixels, stride, sampleW, y).Mean;
            }

            // A nearly all-black photo is a photo, not letterboxing.
            if (overallSum / sampleH < 20)
            {
                return source;
            }

            var maxVerticalTrim = Math.Max(1, sampleH / 5);
            var maxHorizontalTrim = Math.Max(1, sampleW / 5);

            var top = 0;
            while (top < maxVerticalTrim && IsDarkRow(pixels, stride, sampleW, top))
            {
                top++;
            }

            var bottom = sampleH - 1;
            while (bottom > sampleH - 1 - maxVerticalTrim &&
                   IsDarkRow(pixels, stride, sampleW, bottom))
            {
                bottom--;
            }

            var left = 0;
            while (left < maxHorizontalTrim && IsDarkColumn(pixels, stride, sampleW, sampleH, left))
            {
                left++;
            }

            var right = sampleW - 1;
            while (right > sampleW - 1 - maxHorizontalTrim &&
                   IsDarkColumn(pixels, stride, sampleW, sampleH, right))
            {
                right--;
            }

            // Make sure the dark edge isn't simply the dark background of a
            // portrait or a very dark scene. A real bar usually has a strong
            // brightness step immediately after it.
            if (top > 0 && RowStats(pixels, stride, sampleW, top).Mean < 30)
            {
                top = 0;
            }
            if (bottom < sampleH - 1 && RowStats(pixels, stride, sampleW, bottom).Mean < 30)
            {
                bottom = sampleH - 1;
            }
            if (left > 0 && ColumnStats(pixels, stride, sampleW, sampleH, left).Mean < 30)
            {
                left = 0;
            }
            if (right < sampleW - 1 && ColumnStats(pixels, stride, sampleW, sampleH, right).Mean < 30)
            {
                right = sampleW - 1;
            }

            var trimCount = top + (sampleH - 1 - bottom) + left + (sampleW - 1 - right);
            if (trimCount < 2)
            {
                return source;
            }

            var cropX = (int)Math.Floor(left * source.PixelWidth / (double)sampleW);
            var cropY = (int)Math.Floor(top * source.PixelHeight / (double)sampleH);
            var cropRight = (int)Math.Ceiling((sampleW - 1 - right) * source.PixelWidth / (double)sampleW);
            var cropBottom = (int)Math.Ceiling((sampleH - 1 - bottom) * source.PixelHeight / (double)sampleH);
            var cropW = source.PixelWidth - cropX - cropRight;
            var cropH = source.PixelHeight - cropY - cropBottom;

            if (cropW < source.PixelWidth * 0.55 ||
                cropH < source.PixelHeight * 0.55 ||
                cropW < 16 || cropH < 16)
            {
                return source;
            }

            if (cropX == 0 && cropY == 0 &&
                cropW == source.PixelWidth && cropH == source.PixelHeight)
            {
                return source;
            }

            var cropped = new CroppedBitmap(source, new Int32Rect(cropX, cropY, cropW, cropH));
            cropped.Freeze();
            Logger.Info($"Trimmed dark border: {source.PixelWidth}x{source.PixelHeight} -> {cropW}x{cropH}");
            return cropped;
        }
        catch (Exception ex)
        {
            Logger.Warn($"Dark-border detection skipped: {ex.Message}");
            return source;
        }
    }

    private static bool IsDarkRow(byte[] pixels, int stride, int width, int y)
    {
        var stats = RowStats(pixels, stride, width, y);
        return stats.Mean < 18 && stats.StdDev < 8;
    }

    private static bool IsDarkColumn(byte[] pixels, int stride, int width, int height, int x)
    {
        var stats = ColumnStats(pixels, stride, width, height, x);
        return stats.Mean < 18 && stats.StdDev < 8;
    }

    private static (double Mean, double StdDev) RowStats(byte[] pixels, int stride, int width, int y)
    {
        var sum = 0.0;
        var sumSq = 0.0;
        var offset = y * stride;
        for (var x = 0; x < width; x++)
        {
            var i = offset + x * 4;
            var b = pixels[i];
            var g = pixels[i + 1];
            var r = pixels[i + 2];
            var luma = (r * 299 + g * 587 + b * 114) / 1000.0;
            sum += luma;
            sumSq += luma * luma;
        }

        var mean = sum / width;
        var variance = Math.Max(0, sumSq / width - mean * mean);
        return (mean, Math.Sqrt(variance));
    }

    private static (double Mean, double StdDev) ColumnStats(
        byte[] pixels, int stride, int width, int height, int x)
    {
        var sum = 0.0;
        var sumSq = 0.0;
        for (var y = 0; y < height; y++)
        {
            var i = y * stride + x * 4;
            var b = pixels[i];
            var g = pixels[i + 1];
            var r = pixels[i + 2];
            var luma = (r * 299 + g * 587 + b * 114) / 1000.0;
            sum += luma;
            sumSq += luma * luma;
        }

        var mean = sum / height;
        var variance = Math.Max(0, sumSq / height - mean * mean);
        return (mean, Math.Sqrt(variance));
    }

    private static BitmapSource ApplyOrientation(BitmapSource source, int orientation)
    {
        if (orientation is < 2 or > 8)
        {
            return source;
        }

        Transform? transform = orientation switch
        {
            2 => new ScaleTransform(-1, 1),
            3 => new RotateTransform(180),
            4 => new ScaleTransform(1, -1),
            5 => new TransformGroup
            {
                Children = { new ScaleTransform(-1, 1), new RotateTransform(270) }
            },
            6 => new RotateTransform(90),
            7 => new TransformGroup
            {
                Children = { new ScaleTransform(-1, 1), new RotateTransform(90) }
            },
            8 => new RotateTransform(270),
            _ => null
        };

        if (transform is null)
        {
            return source;
        }

        try
        {
            var result = new TransformedBitmap(source, transform);
            result.Freeze();
            return result;
        }
        catch (Exception ex)
        {
            Logger.Warn($"Could not apply EXIF orientation {orientation}: {ex.Message}");
            return source;
        }
    }

    /// <summary>
    /// Minimal EXIF orientation reader. It intentionally only scans JPEG APP1
    /// segments; other formats almost always use orientation 1.
    /// </summary>
    private static int ReadJpegOrientation(Stream stream)
    {
        try
        {
            if (stream.Length < 4)
            {
                return 1;
            }

            stream.Position = 0;
            if (stream.ReadByte() != 0xFF || stream.ReadByte() != 0xD8)
            {
                return 1;
            }

            while (stream.Position + 4 < stream.Length)
            {
                var prefix = stream.ReadByte();
                if (prefix != 0xFF)
                {
                    continue;
                }

                var marker = stream.ReadByte();
                while (marker == 0xFF)
                {
                    marker = stream.ReadByte();
                }

                if (marker < 0)
                {
                    break;
                }

                if (marker == 0xD8)
                {
                    continue;
                }

                // Start of scan or end of image: metadata is behind us.
                if (marker is 0xDA or 0xD9)
                {
                    break;
                }

                var lengthHigh = stream.ReadByte();
                var lengthLow = stream.ReadByte();
                if (lengthHigh < 0 || lengthLow < 0)
                {
                    break;
                }

                var segmentLength = (lengthHigh << 8) | lengthLow;
                if (segmentLength < 2)
                {
                    break;
                }

                if (marker == 0xE1)
                {
                    var payloadLength = segmentLength - 2;
                    if (payloadLength > 0)
                    {
                        var buffer = new byte[payloadLength];
                        var read = 0;
                        while (read < payloadLength)
                        {
                            var chunk = stream.Read(buffer, read, payloadLength - read);
                            if (chunk <= 0)
                            {
                                break;
                            }
                            read += chunk;
                        }

                        var orientation = ParseExifOrientation(buffer, read);
                        if (orientation != 1)
                        {
                            return orientation;
                        }
                    }
                }
                else
                {
                    stream.Seek(segmentLength - 2, SeekOrigin.Current);
                }
            }
        }
        catch
        {
            // A malformed EXIF block should never prevent the photo from showing.
        }

        return 1;
    }

    private static int ParseExifOrientation(byte[] data, int length)
    {
        if (length < 14 || data[0] != (byte)'E' || data[1] != (byte)'x' ||
            data[2] != (byte)'i' || data[3] != (byte)'f' || data[4] != 0 || data[5] != 0)
        {
            return 1;
        }

        var tiff = 6;
        var little = data[tiff] == (byte)'I' && data[tiff + 1] == (byte)'I';
        var big = data[tiff] == (byte)'M' && data[tiff + 1] == (byte)'M';
        if (!little && !big)
        {
            return 1;
        }

        ushort ReadU16(int offset)
        {
            if (offset < 0 || offset + 2 > length)
            {
                return 0;
            }
            return little
                ? (ushort)(data[offset] | (data[offset + 1] << 8))
                : (ushort)((data[offset] << 8) | data[offset + 1]);
        }

        uint ReadU32(int offset)
        {
            if (offset < 0 || offset + 4 > length)
            {
                return 0;
            }
            return little
                ? (uint)(data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16) | (data[offset + 3] << 24))
                : (uint)((data[offset] << 24) | (data[offset + 1] << 16) | (data[offset + 2] << 8) | data[offset + 3]);
        }

        if (ReadU16(tiff + 2) != 42)
        {
            return 1;
        }

        var ifdOffset = (int)ReadU32(tiff + 4);
        var ifd = tiff + ifdOffset;
        if (ifd < tiff || ifd + 2 > length)
        {
            return 1;
        }

        var count = ReadU16(ifd);
        for (var i = 0; i < count; i++)
        {
            var entry = ifd + 2 + i * 12;
            if (entry + 12 > length)
            {
                break;
            }

            var tag = ReadU16(entry);
            if (tag != 0x0112)
            {
                continue;
            }

            var value = ReadU16(entry + 8);
            return value is >= 1 and <= 8 ? value : 1;
        }

        return 1;
    }
}
