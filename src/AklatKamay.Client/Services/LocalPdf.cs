using AklatKamay.Shared.Common;
using AklatKamay.Shared.Contracts;
using AklatKamay.Shared.Pdf;

namespace AklatKamay.Client.Services;

/// <summary>Runs the PDF tools on the visitor's own device, so documents are never uploaded.</summary>
public static class LocalPdf
{
    public sealed record Output(byte[] Content, string FileName, string ContentType = "application/pdf");

    public static Result<Output> Run(string route, IReadOnlyList<byte[]> files, IReadOnlyDictionary<string, string> fields)
    {
        var pdf = new PdfService();
        string Field(string name) => fields.TryGetValue(name, out var value) ? value : "";
        byte[] Single() => files.Count == 1 ? files[0] : throw new PdfOperationException("Choose exactly one PDF for this tool.");

        try
        {
            switch (route)
            {
                case ApiRoutes.PdfMerge:
                    return Result<Output>.Ok(new(pdf.Merge(files), "aklatkamay-merged.pdf"));
                case ApiRoutes.PdfSplit:
                    var parts = pdf.Split(Single(), Field("pages"), bool.TryParse(Field("combine"), out var combine) && combine);
                    return Result<Output>.Ok(parts.Count == 1
                        ? new(parts[0], "aklatkamay-split.pdf")
                        : new(PdfZip.Create(parts), "aklatkamay-split.zip", "application/zip"));
                case ApiRoutes.PdfRotate:
                    if (!int.TryParse(Field("degrees"), out var degrees)) throw new PdfOperationException("Choose a rotation.");
                    return Result<Output>.Ok(new(pdf.Rotate(Single(), degrees, Field("pages")), "aklatkamay-rotated.pdf"));
                case ApiRoutes.PdfImages:
                    var size = Enum.TryParse<ImagePageSize>(Field("pageSize"), true, out var parsed) ? parsed : ImagePageSize.FitImage;
                    return Result<Output>.Ok(new(pdf.ImagesToPdf(files, size), "aklatkamay-images.pdf"));
                case ApiRoutes.PdfCompress:
                    return Result<Output>.Ok(new(pdf.Compress(Single()), "aklatkamay-cleaned.pdf"));
                default:
                    return Result<Output>.Fail("That tool is not available.");
            }
        }
        catch (PdfOperationException ex)
        {
            return Result<Output>.Fail(ex.Message);
        }
    }

    public static Result<ExtractedTextDto> ExtractText(byte[] file)
    {
        try
        {
            var text = new PdfService().ExtractText(file, Limits.MaxTextChars);
            return text.Text.Length == 0
                ? Result<ExtractedTextDto>.Fail("No selectable text found. Scanned pages need OCR.")
                : Result<ExtractedTextDto>.Ok(text);
        }
        catch (PdfOperationException ex)
        {
            return Result<ExtractedTextDto>.Fail(ex.Message);
        }
    }
}
