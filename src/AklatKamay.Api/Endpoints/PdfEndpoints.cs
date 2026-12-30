using System.IO.Compression;
using AklatKamay.Api.Infrastructure;
using AklatKamay.Api.Services;
using AklatKamay.Shared.Common;
using AklatKamay.Shared.Contracts;

namespace AklatKamay.Api.Endpoints;

public static class PdfEndpoints
{
    private sealed record PdfOutput(byte[] Content, string FileName, string ContentType = "application/pdf");

    public static void MapPdfEndpoints(this IEndpointRouteBuilder app, string rateLimitPolicy)
    {
        var group = app.MapGroup("").RequireAuthorization().RequireRateLimiting(rateLimitPolicy);

        group.MapPost(ApiRoutes.PdfMerge, (HttpRequest request, IPdfService pdf, JobTracker tracker, TempFileStore store) =>
            RunAsync(request, JobKind.Merge, tracker, store, (files, _) =>
                new PdfOutput(pdf.Merge(files), "aklatkamay-merged.pdf")));

        group.MapPost(ApiRoutes.PdfSplit, (HttpRequest request, IPdfService pdf, JobTracker tracker, TempFileStore store) =>
            RunAsync(request, JobKind.Split, tracker, store, (files, form) =>
            {
                var parts = pdf.Split(Single(files), form["pages"], bool.TryParse(form["combine"], out var combine) && combine);
                return parts.Count == 1
                    ? new PdfOutput(parts[0], "aklatkamay-split.pdf")
                    : new PdfOutput(Zip(parts), "aklatkamay-split.zip", "application/zip");
            }));

        group.MapPost(ApiRoutes.PdfRotate, (HttpRequest request, IPdfService pdf, JobTracker tracker, TempFileStore store) =>
            RunAsync(request, JobKind.Rotate, tracker, store, (files, form) =>
            {
                if (!int.TryParse(form["degrees"], out var degrees)) throw new PdfOperationException("Choose a rotation.");
                return new PdfOutput(pdf.Rotate(Single(files), degrees, form["pages"]), "aklatkamay-rotated.pdf");
            }));

        group.MapPost(ApiRoutes.PdfImages, (HttpRequest request, IPdfService pdf, JobTracker tracker, TempFileStore store) =>
            RunAsync(request, JobKind.ImagesToPdf, tracker, store, (files, form) =>
            {
                var size = Enum.TryParse<ImagePageSize>(form["pageSize"], true, out var parsed) ? parsed : ImagePageSize.FitImage;
                return new PdfOutput(pdf.ImagesToPdf(files, size), "aklatkamay-images.pdf");
            }));

        group.MapPost(ApiRoutes.PdfCompress, (HttpRequest request, IPdfService pdf, JobTracker tracker, TempFileStore store) =>
            RunAsync(request, JobKind.Compress, tracker, store, (files, _) =>
                new PdfOutput(pdf.Compress(Single(files)), "aklatkamay-cleaned.pdf")));

        group.MapPost(ApiRoutes.PdfInspect, async (HttpRequest request, IPdfService pdf) =>
        {
            try
            {
                var (files, _) = await ReadAsync(request);
                return ApiResults.Ok(pdf.Inspect(Single(files)));
            }
            catch (PdfOperationException ex)
            {
                return ApiResults.Fail<PdfInfoDto>(ex.Message);
            }
        });

        group.MapPost(ApiRoutes.PdfExtractText, async (HttpRequest request, IPdfService pdf, JobTracker tracker) =>
        {
            await using var job = await tracker.StartAsync(request.JobId(), JobKind.ExtractText, 2, request.HttpContext.RequestAborted);
            if (job is null) return ApiResults.Fail<ExtractedTextDto>("That job is already running.");
            try
            {
                var (files, _) = await ReadAsync(request);
                var text = pdf.ExtractText(Single(files), Limits.MaxTextChars);
                if (text.Text.Length == 0) throw new PdfOperationException("No selectable text found. Scanned pages need OCR.");
                await job.CompleteAsync();
                return ApiResults.Ok(text);
            }
            catch (PdfOperationException ex)
            {
                await job.FailAsync(ex.Message);
                return ApiResults.Fail<ExtractedTextDto>(ex.Message);
            }
        });

        app.MapGet(ApiRoutes.Files + "/{token}", (string token, TempFileStore store, HttpContext context) =>
        {
            var file = store.TryClaim(token);
            if (file is null) return ApiResults.Fail<bool>("This download has expired or was already used.", ErrorKind.NotFound);

            context.Items[TempFileCleanupMiddleware.ItemKey] = file;
            return Results.File(file.Path, file.ContentType, file.DownloadName);
        }).RequireAuthorization();
    }

    private static async Task<IResult> RunAsync(
        HttpRequest request,
        JobKind kind,
        JobTracker tracker,
        TempFileStore store,
        Func<IReadOnlyList<byte[]>, IFormCollection, PdfOutput> work)
    {
        var ct = request.HttpContext.RequestAborted;
        await using var job = await tracker.StartAsync(request.JobId(), kind, 4, ct);
        if (job is null) return ApiResults.Fail<DownloadTicketDto>("That job is already running.");

        try
        {
            await job.StepAsync(2, "Reading files");
            var (files, form) = await ReadAsync(request);

            await job.StepAsync(3, "Building your document");
            var output = work(files, form);

            var saved = await store.SaveAsync(output.Content, output.FileName, output.ContentType, ct);
            var url = $"{ApiRoutes.Files}/{saved.Token}";
            await job.CompleteAsync(url, output.FileName);
            return ApiResults.Ok(new DownloadTicketDto(job.JobId, url, output.FileName, output.Content.Length, files.Sum(f => (long)f.Length)));
        }
        catch (PdfOperationException ex)
        {
            await job.FailAsync(ex.Message);
            return ApiResults.Fail<DownloadTicketDto>(ex.Message);
        }
    }

    private static async Task<(IReadOnlyList<byte[]> Files, IFormCollection Form)> ReadAsync(HttpRequest request)
    {
        if (!request.HasFormContentType) throw new PdfOperationException("Upload files as multipart form data.");

        IFormCollection form;
        try
        {
            form = await request.ReadFormAsync(request.HttpContext.RequestAborted);
        }
        catch (Exception ex) when (ex is InvalidDataException or BadHttpRequestException)
        {
            throw new PdfOperationException("The upload is too large or malformed. The limit is 50 MB.");
        }

        if (form.Files.Count == 0) throw new PdfOperationException("Choose a file first.");
        if (form.Files.Count > Limits.MaxFiles) throw new PdfOperationException($"Upload at most {Limits.MaxFiles} files.");
        if (form.Files.Sum(f => f.Length) > Limits.MaxUploadBytes) throw new PdfOperationException("The upload limit is 50 MB.");

        var files = new List<byte[]>(form.Files.Count);
        foreach (var file in form.Files)
        {
            using var buffer = new MemoryStream((int)file.Length);
            await file.CopyToAsync(buffer, request.HttpContext.RequestAborted);
            files.Add(buffer.ToArray());
        }

        return (files, form);
    }

    private static byte[] Single(IReadOnlyList<byte[]> files) =>
        files.Count == 1 ? files[0] : throw new PdfOperationException("Upload exactly one PDF for this tool.");

    private static byte[] Zip(IReadOnlyList<byte[]> parts)
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            for (var i = 0; i < parts.Count; i++)
            {
                using var entry = archive.CreateEntry($"part-{i + 1:D3}.pdf").Open();
                entry.Write(parts[i]);
            }
        }

        return buffer.ToArray();
    }
}
