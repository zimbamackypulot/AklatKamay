using System.IO.Compression;
using System.Net;
using AklatKamay.Api.Infrastructure;
using AklatKamay.Shared.Common;
using AklatKamay.Shared.Contracts;
using Microsoft.Extensions.DependencyInjection;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace AklatKamay.Api.IntegrationTests;

public sealed class PdfEndpointTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly HttpClient _client = factory.SignedInClient();

    private async Task<byte[]> Process(string route, byte[][] files, params (string, string)[] fields)
    {
        var response = await _client.PostFiles(route, files, null, fields);
        var ticket = await response.Read<DownloadTicketDto>();
        Assert.True(ticket.IsSuccess, ticket.Error);
        return await _client.GetByteArrayAsync(ticket.Value!.DownloadUrl);
    }

    [Fact]
    public async Task Merge_combines_pages_in_order()
    {
        var output = await Process(ApiRoutes.PdfMerge, [TestFiles.Pdf(2), TestFiles.Pdf(3)]);

        using var document = TestFiles.Open(output);
        Assert.Equal(5, document.PageCount);
    }

    [Fact]
    public async Task Split_returns_one_pdf_when_combined()
    {
        var output = await Process(ApiRoutes.PdfSplit, [TestFiles.Pdf(5)], ("pages", "1-2,5"), ("combine", "true"));

        using var document = TestFiles.Open(output);
        Assert.Equal(3, document.PageCount);
    }

    [Fact]
    public async Task Split_returns_a_zip_with_one_file_per_range()
    {
        var output = await Process(ApiRoutes.PdfSplit, [TestFiles.Pdf(5)], ("pages", "1-2,5"));

        using var zip = new ZipArchive(new MemoryStream(output));
        Assert.Equal(2, zip.Entries.Count);
    }

    [Theory]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public async Task Rotate_turns_only_the_chosen_pages(int degrees)
    {
        var output = await Process(ApiRoutes.PdfRotate, [TestFiles.Pdf(2)], ("degrees", degrees.ToString()), ("pages", "2"));

        using var document = TestFiles.Open(output);
        Assert.Equal(0, document.Pages[0].Rotate);
        Assert.Equal(degrees, document.Pages[1].Rotate);
    }

    [Fact]
    public async Task Images_become_one_page_each()
    {
        var output = await Process(ApiRoutes.PdfImages, [TestFiles.Png, TestFiles.Png], ("pageSize", "A4"));

        using var document = TestFiles.Open(output);
        Assert.Equal(2, document.PageCount);
        // The test image is wider than tall, so the A4 page is landscape.
        Assert.Equal(842, document.Pages[0].Width.Point, 1);
        Assert.Equal(595, document.Pages[0].Height.Point, 1);
    }

    [Fact]
    public async Task Clean_up_keeps_every_page()
    {
        var output = await Process(ApiRoutes.PdfCompress, [TestFiles.Pdf(3)]);

        using var document = TestFiles.Open(output);
        Assert.Equal(3, document.PageCount);
    }

    [Fact]
    public async Task Extracts_text_without_writing_temp_files()
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        builder.AddPage(595, 842).AddText("Hello from AklatKamay", 12, new PdfPoint(50, 700), font);
        var before = factory.TempFiles().Length;

        var result = await (await _client.PostFiles(ApiRoutes.PdfExtractText, [builder.Build()])).Read<ExtractedTextDto>();

        Assert.Contains("Hello from AklatKamay", result.Value!.Text);
        Assert.Equal(before, factory.TempFiles().Length);
    }

    [Fact]
    public async Task Inspect_lists_pages()
    {
        var result = await (await _client.PostFiles(ApiRoutes.PdfInspect, [TestFiles.Pdf(4)])).Read<PdfInfoDto>();

        Assert.Equal(4, result.Value!.PageCount);
    }

    [Theory]
    [InlineData(ApiRoutes.PdfMerge)]
    [InlineData(ApiRoutes.PdfSplit)]
    [InlineData(ApiRoutes.PdfCompress)]
    [InlineData(ApiRoutes.PdfImages)]
    public async Task Rejects_files_of_the_wrong_type(string route)
    {
        byte[][] files = route == ApiRoutes.PdfMerge ? ["not a pdf"u8.ToArray(), "nope"u8.ToArray()] : ["not a pdf"u8.ToArray()];

        var response = await _client.PostFiles(route, files);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False((await response.Read<DownloadTicketDto>()).IsSuccess);
    }

    [Fact]
    public async Task A_download_works_once_and_removes_the_file()
    {
        using var isolated = new ApiFactory();
        var client = isolated.SignedInClient();
        var ticket = (await (await client.PostFiles(ApiRoutes.PdfCompress, [TestFiles.Pdf(1)])).Read<DownloadTicketDto>()).Value!;
        Assert.Single(isolated.TempFiles());

        var first = await client.GetAsync(ticket.DownloadUrl);
        await first.Content.ReadAsByteArrayAsync();
        var second = await client.GetAsync(ticket.DownloadUrl);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal("attachment", first.Content.Headers.ContentDisposition!.DispositionType);
        Assert.Equal(HttpStatusCode.NotFound, second.StatusCode);
        await WaitUntil(() => isolated.TempFiles().Length == 0);
    }

    [Fact]
    public async Task Files_never_downloaded_expire()
    {
        using var isolated = new ApiFactory();
        _ = isolated.SignedInClient();
        var time = new ManualTime();
        var store = new TempFileStore(
            Microsoft.Extensions.Options.Options.Create(new JobOptions { TempDirectory = isolated.TempDirectory, FileTtlMinutes = 10 }),
            time,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<TempFileStore>.Instance);
        var file = await store.SaveAsync([1, 2, 3], "a.pdf", "application/pdf", default);

        store.SweepExpired();
        Assert.True(File.Exists(file.Path));
        time.Now += TimeSpan.FromMinutes(11);
        Assert.Null(store.TryClaim(file.Token));
        store.SweepExpired();

        Assert.False(File.Exists(file.Path));
        Assert.Equal(1, store.CleanedCount);
    }

    internal static async Task WaitUntil(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++) await Task.Delay(50);
        Assert.True(condition());
    }

    private sealed class ManualTime : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
