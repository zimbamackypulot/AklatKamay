using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AklatKamay.Shared.Common;
using AklatKamay.Shared.Contracts;

namespace AklatKamay.Client.Services;

public sealed record UploadFile(string Name, string ContentType, byte[] Content)
{
    public Guid Id { get; } = Guid.NewGuid();
}

public interface IAklatApi
{
    Task<Result<DownloadTicketDto>> ProcessPdfAsync(string route, IReadOnlyList<UploadFile> files, IReadOnlyDictionary<string, string> fields, Guid jobId);
    Task<Result<ExtractedTextDto>> ExtractTextAsync(UploadFile file, Guid jobId);
    Task<Result<TextResultDto>> ParaphraseAsync(ParaphraseRequest request, Guid jobId, string? geminiKey);
    Task<Result<TextResultDto>> SummarizeAsync(SummarizeRequest request, Guid jobId, string? geminiKey);
    Task<Result<GrammarResultDto>> CheckGrammarAsync(GrammarRequest request, Guid jobId, string? geminiKey);
    Task<Result<TextResultDto>> TranslateAsync(TranslateRequest request, Guid jobId, string? geminiKey);
    Task<Result<TextResultDto>> HumanizeAsync(HumanizeRequest request, Guid jobId, string? geminiKey);
    Task<Result<TextResultDto>> DetectAsync(DetectRequest request, Guid jobId, string? geminiKey);
    Task<Result<TextResultDto>> CreateAsync(CreateRequest request, Guid jobId, string? geminiKey);
    Task<Result<bool>> SendFeedbackAsync(ContactFormDto form);
    string AbsoluteUrl(string relative);
}

public sealed class AklatApi(HttpClient http, ClientSettings settings) : IAklatApi
{
    public Task<Result<DownloadTicketDto>> ProcessPdfAsync(
        string route, IReadOnlyList<UploadFile> files, IReadOnlyDictionary<string, string> fields, Guid jobId) =>
        SendAsync<DownloadTicketDto>(route, Multipart(files, fields), jobId);

    public Task<Result<ExtractedTextDto>> ExtractTextAsync(UploadFile file, Guid jobId) =>
        SendAsync<ExtractedTextDto>(ApiRoutes.PdfExtractText, Multipart([file], new Dictionary<string, string>()), jobId);

    public Task<Result<TextResultDto>> ParaphraseAsync(ParaphraseRequest request, Guid jobId, string? geminiKey) =>
        SendAsync<TextResultDto>(ApiRoutes.Paraphrase, Json(request), jobId, geminiKey);

    public Task<Result<TextResultDto>> SummarizeAsync(SummarizeRequest request, Guid jobId, string? geminiKey) =>
        SendAsync<TextResultDto>(ApiRoutes.Summarize, Json(request), jobId, geminiKey);

    public Task<Result<GrammarResultDto>> CheckGrammarAsync(GrammarRequest request, Guid jobId, string? geminiKey) =>
        SendAsync<GrammarResultDto>(ApiRoutes.Grammar, Json(request), jobId, geminiKey);

    public Task<Result<TextResultDto>> TranslateAsync(TranslateRequest request, Guid jobId, string? geminiKey) =>
        SendAsync<TextResultDto>(ApiRoutes.Translate, Json(request), jobId, geminiKey);

    public Task<Result<TextResultDto>> HumanizeAsync(HumanizeRequest request, Guid jobId, string? geminiKey) =>
        SendAsync<TextResultDto>(ApiRoutes.Humanize, Json(request), jobId, geminiKey);

    public Task<Result<TextResultDto>> DetectAsync(DetectRequest request, Guid jobId, string? geminiKey) =>
        SendAsync<TextResultDto>(ApiRoutes.Detect, Json(request), jobId, geminiKey);

    public Task<Result<TextResultDto>> CreateAsync(CreateRequest request, Guid jobId, string? geminiKey) =>
        SendAsync<TextResultDto>(ApiRoutes.Create, Json(request), jobId, geminiKey);

    public Task<Result<bool>> SendFeedbackAsync(ContactFormDto form) =>
        SendAsync<bool>(ApiRoutes.Feedback, Json(form), null);

    public string AbsoluteUrl(string relative) => new Uri(settings.ApiBase, relative.TrimStart('/')).ToString();

    private static JsonContent Json<T>(T value) => JsonContent.Create(value, options: AppJson.Options);

    private static MultipartFormDataContent Multipart(IReadOnlyList<UploadFile> files, IReadOnlyDictionary<string, string> fields)
    {
        var content = new MultipartFormDataContent();
        foreach (var (key, value) in fields) content.Add(new StringContent(value), key);
        foreach (var file in files)
        {
            var part = new ByteArrayContent(file.Content);
            part.Headers.ContentType = new MediaTypeHeaderValue(
                string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType);
            // The server never needs the real file name, so it is not sent.
            content.Add(part, "files", "upload");
        }

        return content;
    }

    private async Task<Result<T>> SendAsync<T>(string route, HttpContent content, Guid? jobId, string? geminiKey = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, route.TrimStart('/')) { Content = content };
        request.Headers.Add(ApiHeaders.Client, "1");
        if (jobId is { } id) request.Headers.Add(ApiHeaders.JobId, id.ToString());

        var key = geminiKey?.Trim();
        if (!string.IsNullOrEmpty(key) && !request.Headers.TryAddWithoutValidation(ApiHeaders.GeminiKey, key))
        {
            return Result<T>.Fail("That API key is not valid.");
        }

        try
        {
            using var response = await http.SendAsync(request);
            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
                return Result<T>.Fail("Your session has ended. Log in again.", ErrorKind.Unexpected);
            var result = await response.Content.ReadFromJsonAsync<Result<T>>(AppJson.Options);
            return result is { IsSuccess: true } || !string.IsNullOrEmpty(result?.Error)
                ? result!
                : Result<T>.Fail($"The server returned HTTP {(int)response.StatusCode}.", ErrorKind.Unexpected);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException or NotSupportedException)
        {
            return Result<T>.Fail("Could not reach the server. Check your connection and try again.", ErrorKind.Unexpected);
        }
    }
}
