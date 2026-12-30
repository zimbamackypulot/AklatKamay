using System.Net.Http.Json;
using System.Text.Json;
using AklatKamay.Shared.Common;
using AklatKamay.Shared.Contracts;

namespace AklatKamay.Client.Services;

public interface IFeedbackSender
{
    Task<Result<bool>> SendAsync(ContactFormDto form);
}

/// <summary>
/// Web3Forms' free plan only accepts browser submissions, so a configured public access key is used directly.
/// Without one, the message goes through the API.
/// </summary>
public sealed class FeedbackSender(HttpClient http, ClientSettings settings, IAklatApi api) : IFeedbackSender
{
    public async Task<Result<bool>> SendAsync(ContactFormDto form)
    {
        if (!string.IsNullOrEmpty(form.BotCheck)) return Result<bool>.Ok(true);
        if (Validation.FirstError(form) is { } invalid) return Result<bool>.Fail(invalid);
        if (string.IsNullOrWhiteSpace(settings.Web3FormsAccessKey)) return await api.SendFeedbackAsync(form);

        try
        {
            using var response = await http.PostAsJsonAsync(
                Web3FormsPayload.Endpoint, Web3FormsPayload.FromForm(settings.Web3FormsAccessKey, form));
            var body = await response.Content.ReadFromJsonAsync<JsonElement>();
            return response.IsSuccessStatusCode && body.TryGetProperty("success", out var ok) && ok.ValueKind == JsonValueKind.True
                ? Result<bool>.Ok(true)
                : Result<bool>.Fail("The message could not be delivered.", ErrorKind.Unexpected);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException or NotSupportedException)
        {
            return Result<bool>.Fail("The mail service is unreachable.", ErrorKind.Unexpected);
        }
    }
}
