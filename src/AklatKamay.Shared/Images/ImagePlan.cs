namespace AklatKamay.Shared.Images;

/// <summary>What to draw: a region of the source, scaled to Width x Height, saved as Type.</summary>
public sealed record ImageEdit(string Type, double Quality, int Width, int Height, int CropX, int CropY, int CropWidth, int CropHeight);

public static class ImagePlan
{
    public const int MaxSide = 10_000;
    /// <summary>Larger canvases fail or freeze on many phones.</summary>
    public const long MaxPixels = 40_000_000;

    public const string Jpeg = "image/jpeg", Png = "image/png", WebP = "image/webp";

    /// <summary>Keeps the input format where browsers can write it, otherwise PNG.</summary>
    public static string SameType(string type) => type is Jpeg or WebP ? type : Png;

    public static string Extension(string type) => type switch { Jpeg => ".jpg", WebP => ".webp", _ => ".png" };

    public static ImageEdit Whole(int width, int height, string type, double quality = 0.92) =>
        new(type, quality, width, height, 0, 0, width, height);

    /// <summary>
    /// New size from a width and/or height in pixels. With keepShape the picture fits inside them;
    /// without it they are used as given. A missing side follows the other.
    /// </summary>
    public static (int Width, int Height) Resize(int width, int height, int? wantedWidth, int? wantedHeight, bool keepShape)
    {
        if (wantedWidth is null && wantedHeight is null) return (width, height);
        if (!keepShape) return (Side(wantedWidth ?? width), Side(wantedHeight ?? height));

        var scale = Math.Min(
            wantedWidth is { } w ? (double)w / width : double.MaxValue,
            wantedHeight is { } h ? (double)h / height : double.MaxValue);
        return Scale(width, height, scale);
    }

    public static (int Width, int Height) Scale(int width, int height, double scale) =>
        (Side((int)Math.Round(width * scale)), Side((int)Math.Round(height * scale)));

    /// <summary>Shrinks so the longer side is at most maxSide. Never enlarges.</summary>
    public static (int Width, int Height) FitWithin(int width, int height, int? maxSide) =>
        maxSide is { } max && max < Math.Max(width, height) ? Scale(width, height, (double)max / Math.Max(width, height)) : (width, height);

    /// <summary>The largest centred box with the given width-to-height ratio.</summary>
    public static (int X, int Y, int Width, int Height) Centre(int width, int height, double ratio)
    {
        var (w, h) = (double)width / height > ratio
            ? ((int)Math.Round(height * ratio), height)
            : (width, (int)Math.Round(width / ratio));
        return ((width - w) / 2, (height - h) / 2, w, h);
    }

    /// <summary>Returns why the edit cannot be made, or null.</summary>
    public static string? Check(ImageEdit edit, int sourceWidth, int sourceHeight)
    {
        if (edit.Width < 1 || edit.Height < 1) return "The size must be at least 1 pixel.";
        if (edit.Width > MaxSide || edit.Height > MaxSide || (long)edit.Width * edit.Height > MaxPixels)
            return "That size is too large. Use at most 10,000 pixels a side and 40 megapixels.";
        if (edit.CropX < 0 || edit.CropY < 0 || edit.CropWidth < 1 || edit.CropHeight < 1
            || edit.CropX + edit.CropWidth > sourceWidth || edit.CropY + edit.CropHeight > sourceHeight)
            return "The crop area must be inside the picture.";
        return null;
    }

    private static int Side(int value) => Math.Max(1, value);
}
