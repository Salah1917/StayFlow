using SkiaSharp;

namespace StayFlow.Modules.Media.Services;

public sealed record ImageVariantBytes(
    string Label,
    int Width,
    int Height,
    byte[] Content,
    string ContentType);

public interface IImageProcessor
{
    Task<IReadOnlyList<ImageVariantBytes>> CreateVariantsAsync(
        byte[] source,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// SkiaSharp-backed image processor generating thumbnail (400px), medium (1024px),
/// and large (1920px) JPEG variants. Re-encoding via Skia strips all EXIF, GPS,
/// XMP, and IPTC metadata segments so exact host coordinates never leak.
/// </summary>
public sealed class SkiaImageProcessor : IImageProcessor
{
    private static readonly (string Label, int MaxWidth)[] VariantSpecs =
    [
        ("thumbnail", 400),
        ("medium", 1024),
        ("large", 1920)
    ];

    public Task<IReadOnlyList<ImageVariantBytes>> CreateVariantsAsync(
        byte[] source,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        using var inputStream = new MemoryStream(source, writable: false);
        using var codec = SKCodec.Create(inputStream)
            ?? throw new InvalidOperationException("Unable to decode image bytes.");

        using var decoded = SKBitmap.Decode(codec)
            ?? throw new InvalidOperationException("Unable to decode bitmap.");

        using var oriented = ApplyExifOrientation(decoded, codec.EncodedOrigin);

        var results = new List<ImageVariantBytes>(VariantSpecs.Length);

        foreach (var (label, maxWidth) in VariantSpecs)
        {
            cancellationToken.ThrowIfCancellationRequested();

            SKBitmap targetBitmap = oriented;
            SKBitmap? resizedBitmap = null;

            try
            {
                if (oriented.Width > maxWidth)
                {
                    var targetHeight = Math.Max(1, (int)Math.Round(oriented.Height * (maxWidth / (double)oriented.Width)));
                    var info = new SKImageInfo(maxWidth, targetHeight, oriented.ColorType, oriented.AlphaType);
                    resizedBitmap = oriented.Resize(info, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear))
                        ?? throw new InvalidOperationException($"Failed to resize image to width {maxWidth}.");
                    targetBitmap = resizedBitmap;
                }

                using var skImage = SKImage.FromBitmap(targetBitmap);
                using var encoded = skImage.Encode(SKEncodedImageFormat.Jpeg, 85);

                results.Add(new ImageVariantBytes(
                    label,
                    targetBitmap.Width,
                    targetBitmap.Height,
                    encoded.ToArray(),
                    "image/jpeg"));
            }
            finally
            {
                resizedBitmap?.Dispose();
            }
        }

        return Task.FromResult<IReadOnlyList<ImageVariantBytes>>(results);
    }

    private static SKBitmap ApplyExifOrientation(SKBitmap bitmap, SKEncodedOrigin origin)
    {
        if (origin is SKEncodedOrigin.TopLeft or SKEncodedOrigin.Default)
        {
            return bitmap.Copy();
        }

        var rotated = origin is SKEncodedOrigin.RightTop or SKEncodedOrigin.LeftBottom
            or SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightBottom
            ? new SKBitmap(bitmap.Height, bitmap.Width, bitmap.ColorType, bitmap.AlphaType)
            : new SKBitmap(bitmap.Width, bitmap.Height, bitmap.ColorType, bitmap.AlphaType);

        using var canvas = new SKCanvas(rotated);
        switch (origin)
        {
            case SKEncodedOrigin.TopRight:
                canvas.Scale(-1, 1, bitmap.Width / 2f, 0);
                break;
            case SKEncodedOrigin.BottomRight:
                canvas.RotateDegrees(180, bitmap.Width / 2f, bitmap.Height / 2f);
                break;
            case SKEncodedOrigin.BottomLeft:
                canvas.Scale(1, -1, 0, bitmap.Height / 2f);
                break;
            case SKEncodedOrigin.RightTop:
                canvas.Translate(rotated.Width, 0);
                canvas.RotateDegrees(90);
                break;
            case SKEncodedOrigin.LeftBottom:
                canvas.Translate(0, rotated.Height);
                canvas.RotateDegrees(270);
                break;
            case SKEncodedOrigin.LeftTop:
                canvas.Translate(rotated.Width, 0);
                canvas.RotateDegrees(90);
                canvas.Scale(1, -1, 0, bitmap.Height / 2f);
                break;
            case SKEncodedOrigin.RightBottom:
                canvas.Translate(0, rotated.Height);
                canvas.RotateDegrees(270);
                canvas.Scale(1, -1, 0, bitmap.Height / 2f);
                break;
        }

        canvas.DrawBitmap(bitmap, 0, 0);
        canvas.Flush();
        return rotated;
    }
}
