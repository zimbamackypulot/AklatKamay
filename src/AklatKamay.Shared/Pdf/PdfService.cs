using System.Text;
using AklatKamay.Shared.Common;
using AklatKamay.Shared.Contracts;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace AklatKamay.Shared.Pdf;

/// <summary>A problem the user can fix. The message is safe to show and contains no document content.</summary>
public sealed class PdfOperationException(string message) : Exception(message);

public interface IPdfService
{
    PdfInfoDto Inspect(byte[] pdf);
    byte[] Merge(IReadOnlyList<byte[]> pdfs);
    IReadOnlyList<byte[]> Split(byte[] pdf, string? pages, bool combine);
    byte[] Rotate(byte[] pdf, int degrees, string? pages);
    byte[] ImagesToPdf(IReadOnlyList<byte[]> images, ImagePageSize size);
    byte[] Compress(byte[] pdf);
    ExtractedTextDto ExtractText(byte[] pdf, int maxChars);
}

public sealed class PdfService : IPdfService
{
    private const string Unreadable = "A file could not be read. It may be damaged, password-protected or not a PDF.";

    public PdfInfoDto Inspect(byte[] pdf)
    {
        using var document = Open(pdf, PdfDocumentOpenMode.Import);
        var pages = Enumerable.Range(0, document.PageCount)
            .Select(i => document.Pages[i])
            .Select((p, i) => new PdfPageDto(i + 1, p.Width.Point, p.Height.Point, p.Rotate))
            .ToList();
        return new PdfInfoDto(document.PageCount, pages);
    }

    public byte[] Merge(IReadOnlyList<byte[]> pdfs)
    {
        if (pdfs.Count < 2) throw new PdfOperationException("Choose at least two PDFs to merge.");

        using var output = new PdfDocument();
        foreach (var pdf in pdfs)
        {
            using var input = Open(pdf, PdfDocumentOpenMode.Import);
            if (output.PageCount + input.PageCount > Limits.MaxPages) throw new PdfOperationException("Too many pages.");
            foreach (var page in input.Pages) output.AddPage(page);
        }

        return Save(output);
    }

    public IReadOnlyList<byte[]> Split(byte[] pdf, string? pages, bool combine)
    {
        using var input = Open(pdf, PdfDocumentOpenMode.Import);
        IReadOnlyList<IReadOnlyList<int>> groups = string.IsNullOrWhiteSpace(pages)
            ? [.. Enumerable.Range(1, input.PageCount).Select(n => new[] { n })]
            : Ranges(pages, input.PageCount);
        if (combine) groups = [[.. groups.SelectMany(g => g)]];

        var outputs = new List<byte[]>(groups.Count);
        long total = 0;
        foreach (var group in groups)
        {
            using var output = new PdfDocument();
            foreach (var number in group) output.AddPage(input.Pages[number - 1]);
            var bytes = Save(output);

            // Shared resources are copied into every part, so splitting can multiply the size.
            total += bytes.Length;
            if (total > Limits.MaxUploadBytes * 4) throw new PdfOperationException("The split result is too large. Split fewer pages.");
            outputs.Add(bytes);
        }

        return outputs;
    }

    public byte[] Rotate(byte[] pdf, int degrees, string? pages)
    {
        if (degrees is not (90 or 180 or 270)) throw new PdfOperationException("Rotation must be 90, 180 or 270 degrees.");

        using var document = Open(pdf, PdfDocumentOpenMode.Modify);
        var numbers = string.IsNullOrWhiteSpace(pages)
            ? Enumerable.Range(1, document.PageCount)
            : Ranges(pages, document.PageCount).SelectMany(g => g).Distinct();
        foreach (var number in numbers)
        {
            var page = document.Pages[number - 1];
            page.Rotate = ((page.Rotate + degrees) % 360 + 360) % 360;
        }

        return Save(document);
    }

    public byte[] ImagesToPdf(IReadOnlyList<byte[]> images, ImagePageSize size)
    {
        if (images.Count == 0) throw new PdfOperationException("Choose at least one image.");

        using var document = new PdfDocument();
        foreach (var bytes in images)
        {
            if (!IsJpeg(bytes) && !IsPng(bytes)) throw new PdfOperationException("Only JPEG and PNG images are supported.");

            try
            {
                using var stream = new MemoryStream(bytes, 0, bytes.Length, false, true);
                using var image = XImage.FromStream(stream);
                AddImagePage(document, image, size, JpegRotation(bytes));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                throw new PdfOperationException("An image could not be read. It may be damaged.");
            }
        }

        return Save(document);
    }

    public byte[] Compress(byte[] pdf)
    {
        // Copying pages into a fresh document drops unused objects and old revisions.
        using var input = Open(pdf, PdfDocumentOpenMode.Import);
        using var output = new PdfDocument();
        output.Options.CompressContentStreams = true;
        output.Options.NoCompression = false;
        output.Options.FlateEncodeMode = PdfFlateEncodeMode.BestCompression;
        foreach (var page in input.Pages) output.AddPage(page);
        return Save(output);
    }

    /// <summary>Builds a new PDF from the listed pages, in that order, each turned by the extra degrees.</summary>
    public byte[] Arrange(byte[] pdf, IReadOnlyList<(int Page, int Turn)> pages)
    {
        if (pages.Count == 0) throw new PdfOperationException("Keep at least one page.");
        if (pages.Count > Limits.MaxPages) throw new PdfOperationException("Too many pages.");

        using var input = Open(pdf, PdfDocumentOpenMode.Import);
        using var output = new PdfDocument();
        foreach (var (number, turn) in pages)
        {
            if (number < 1 || number > input.PageCount) throw new PdfOperationException("That page does not exist.");
            var page = output.AddPage(input.Pages[number - 1]);
            page.Rotate = ((input.Pages[number - 1].Rotate + turn) % 360 + 360) % 360;
        }

        return Save(output);
    }

    public ExtractedTextDto ExtractText(byte[] pdf, int maxChars)
    {
        try
        {
            using var document = UglyToad.PdfPig.PdfDocument.Open(pdf);
            if (document.NumberOfPages > Limits.MaxPages) throw new PdfOperationException("Too many pages.");

            var text = new StringBuilder();
            foreach (var page in document.GetPages())
            {
                text.AppendLine(UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor.ContentOrderTextExtractor.GetText(page));
                if (text.Length > maxChars) break;
            }

            var value = text.ToString().Trim();
            var truncated = value.Length > maxChars;
            return new ExtractedTextDto(truncated ? value[..maxChars] : value, document.NumberOfPages, truncated);
        }
        catch (Exception ex) when (ex is not (PdfOperationException or OutOfMemoryException))
        {
            throw new PdfOperationException(Unreadable);
        }
    }

    private static PdfDocument Open(byte[] pdf, PdfDocumentOpenMode mode)
    {
        PdfDocument document;
        try
        {
            document = PdfReader.Open(new MemoryStream(pdf, writable: false), mode);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new PdfOperationException(Unreadable);
        }

        if (document.PageCount is > 0 and <= Limits.MaxPages) return document;
        document.Dispose();
        throw new PdfOperationException($"A PDF must have between 1 and {Limits.MaxPages} pages.");
    }

    private static IReadOnlyList<IReadOnlyList<int>> Ranges(string spec, int pageCount)
    {
        var parsed = Shared.Text.PageRanges.Parse(spec, pageCount);
        return parsed.IsSuccess ? parsed.Value! : throw new PdfOperationException(parsed.Error!);
    }

    private static byte[] Save(PdfDocument document)
    {
        using var stream = new MemoryStream();
        document.Save(stream, false);
        return stream.ToArray();
    }

    private static void AddImagePage(PdfDocument document, XImage image, ImagePageSize size, int rotation)
    {
        double width = image.PointWidth, height = image.PointHeight;
        var sideways = rotation is 90 or 270;
        var (visibleWidth, visibleHeight) = sideways ? (height, width) : (width, height);

        double pageWidth = visibleWidth, pageHeight = visibleHeight, margin = 0;
        if (size == ImagePageSize.A4)
        {
            (pageWidth, pageHeight) = visibleWidth > visibleHeight ? (842d, 595d) : (595d, 842d);
            margin = 24;
        }

        var scale = Math.Min((pageWidth - 2 * margin) / visibleWidth, (pageHeight - 2 * margin) / visibleHeight);
        if (size == ImagePageSize.FitImage)
        {
            // PDF pages are limited to 14400 points per side.
            scale = Math.Min(1, 14400 / Math.Max(visibleWidth, visibleHeight));
            pageWidth *= scale;
            pageHeight *= scale;
        }

        var page = document.AddPage();
        page.Width = XUnit.FromPoint(pageWidth);
        page.Height = XUnit.FromPoint(pageHeight);

        using var graphics = XGraphics.FromPdfPage(page);
        graphics.TranslateTransform(pageWidth / 2, pageHeight / 2);
        graphics.RotateTransform(rotation);
        graphics.DrawImage(image, -width * scale / 2, -height * scale / 2, width * scale, height * scale);
    }

    private static bool IsJpeg(byte[] b) => b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF;

    private static bool IsPng(byte[] b) => b.AsSpan().StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47]);

    /// <summary>Phone cameras store rotation in EXIF instead of rotating the pixels.</summary>
    internal static int JpegRotation(byte[] data)
    {
        if (!IsJpeg(data)) return 0;

        for (var i = 2; i + 4 < data.Length && data[i] == 0xFF;)
        {
            var length = (data[i + 2] << 8) | data[i + 3];
            if (data[i + 1] == 0xE1 && i + 4 + 6 + 8 <= data.Length && data.AsSpan(i + 4, 4).SequenceEqual("Exif"u8))
            {
                var tiff = i + 10;
                var little = data[tiff] == 'I';
                int U16(int at) => at + 2 > data.Length ? 0 : little ? data[at] | (data[at + 1] << 8) : (data[at] << 8) | data[at + 1];
                int U32(int at) => little ? U16(at) | (U16(at + 2) << 16) : (U16(at) << 16) | U16(at + 2);

                var offset = U32(tiff + 4);
                if (offset < 8 || offset > data.Length - tiff) return 0;
                var ifd = tiff + offset;
                for (var n = 0; n < U16(ifd); n++)
                {
                    var entry = ifd + 2 + n * 12;
                    if (U16(entry) == 0x0112)
                    {
                        return U16(entry + 8) switch { 3 => 180, 6 => 90, 8 => 270, _ => 0 };
                    }
                }

                return 0;
            }

            if (data[i + 1] == 0xDA || length < 2) break;
            i += 2 + length;
        }

        return 0;
    }
}
