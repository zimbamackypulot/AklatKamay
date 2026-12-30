using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using AklatKamay.Api.Infrastructure;
using AklatKamay.Shared.Common;
using AklatKamay.Shared.Contracts;
using Microsoft.Extensions.Options;

namespace AklatKamay.Api.Services;

public interface IWeb3FormsService
{
    bool IsConfigured { get; }
    Task<Result<bool>> SendFeedbackAsync(ContactFormDto form, CancellationToken ct);
    Task<Result<bool>> SendAdminAlertAsync(string category, string detail, CancellationToken ct);
}

public sealed class Web3FormsService(HttpClient http, IOptions<Web3FormsOptions> options) : IWeb3FormsService
{
    public bool IsConfigured => !string.IsNullOrWhiteSpace(options.Value.AccessKey);

    public async Task<Result<bool>> SendFeedbackAsync(ContactFormDto form, CancellationToken ct)
    {
        // Pretend success so bots learn nothing, and send nothing.
        if (!string.IsNullOrEmpty(form.BotCheck)) return Result<bool>.Ok(true);
        if (Validation.FirstError(form) is { } invalid) return Result<bool>.Fail(invalid);
        if (!IsConfigured) return NotConfigured();

        return await PostAsync(Web3FormsPayload.FromForm(options.Value.AccessKey, form), ct);
    }

    public async Task<Result<bool>> SendAdminAlertAsync(string category, string detail, CancellationToken ct)
    {
        if (!IsConfigured) return NotConfigured();

        return await PostAsync(new Web3FormsPayload(
            options.Value.AccessKey,
            $"[{Brand.Name}][ALERT] {category}",
            $"{Brand.Name} server",
            $"{detail}\nTime (UTC): {DateTimeOffset.UtcNow:u}"), ct);
    }

    private static Result<bool> NotConfigured() =>
        Result<bool>.Fail("Feedback email is not configured on this server.", ErrorKind.ProviderUnavailable);

    private async Task<Result<bool>> PostAsync(Web3FormsPayload payload, CancellationToken ct)
    {
        try
        {
            using var response = await http.PostAsJsonAsync(Web3FormsPayload.Endpoint, payload, ct);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                return Result<bool>.Fail("Too many messages. Try again later.", ErrorKind.RateLimited);
            }

            if (response.StatusCode == HttpStatusCode.Forbidden)
            {
                return Result<bool>.Fail(
                    "Web3Forms refused a server-side send. It needs a paid plan with this server's IP allow-listed.",
                    ErrorKind.ProviderUnavailable);
            }

            var body = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            return response.IsSuccessStatusCode && body.TryGetProperty("success", out var ok) && ok.ValueKind == JsonValueKind.True
                ? Result<bool>.Ok(true)
                : Result<bool>.Fail("The message could not be delivered.", ErrorKind.ProviderUnavailable);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or NotSupportedException
            || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            return Result<bool>.Fail("The mail service is unreachable.", ErrorKind.ProviderUnavailable);
        }
    }
}

/// <summary>Updates admin telemetry and sends throttled, metadata-only email alerts.</summary>
public sealed class AdminAlerts(
    JobTracker tracker,
    IServiceScopeFactory scopes,
    IOptions<Web3FormsOptions> options,
    TimeProvider time,
    ILogger<AdminAlerts> logger) : IProviderEvents
{
    private readonly ConcurrentDictionary<string, DateTimeOffset> _lastSent = new();

    public async Task FallbackAsync(ProviderKind from, ProviderKind to)
    {
        await tracker.RecordFallbackAsync();
        Send("Provider fallback", $"Requests fell back from {from} to {to}.");
    }

    public async Task RateLimitedAsync(ProviderKind provider)
    {
        await tracker.RecordRateLimitAsync();
        Send("Provider rate limit", $"{provider} reported a rate limit.");
    }

    public async Task ClientRateLimitedAsync()
    {
        await tracker.RecordRateLimitAsync();
        Send("API rate limit", "A client hit the request rate limit.");
    }

    private void Send(string category, string detail)
    {
        if (!options.Value.AdminAlertsEnabled) return;

        var now = time.GetUtcNow();
        var cooldown = TimeSpan.FromMinutes(options.Value.AlertCooldownMinutes);
        if (_lastSent.TryGetValue(category, out var last) && now - last < cooldown) return;
        _lastSent[category] = now;

        // Never make the user's request wait for an email.
        _ = Task.Run(async () =>
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var result = await scope.ServiceProvider.GetRequiredService<IWeb3FormsService>()
                    .SendAdminAlertAsync(category, detail, CancellationToken.None);
                if (!result.IsSuccess) logger.LogWarning("Admin alert not sent: {Reason}", result.Error);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Admin alert failed.");
            }
        });
    }
}
