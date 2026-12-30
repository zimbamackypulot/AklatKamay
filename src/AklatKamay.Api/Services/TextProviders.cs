using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using AklatKamay.Api.Infrastructure;
using AklatKamay.Shared.Contracts;
using Microsoft.Extensions.Options;

namespace AklatKamay.Api.Services;

public sealed record ProviderContext(string? UserGeminiKey);

public sealed class ProviderException(string message, bool rateLimited = false, bool busy = false) : Exception(message)
{
    public bool RateLimited { get; } = rateLimited;

    /// <summary>A short-lived overload that is worth trying again.</summary>
    public bool Busy { get; } = busy;
}

/// <summary>Add an implementation and register it to plug in another free provider.</summary>
public interface ITextProvider
{
    ProviderKind Kind { get; }
    string Description { get; }
    bool IsConfigured(ProviderContext context);
    Task<string> CompleteAsync(string instructions, string text, ProviderContext context, CancellationToken ct);
}

public sealed class GeminiClient(HttpClient http, IOptions<ProviderOptions> options)
{
    private static readonly TimeSpan[] RetryDelays = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3)];

    public async Task<string> GenerateAsync(string apiKey, string instructions, string text, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return await SendOnceAsync(apiKey, instructions, text, ct);
            }
            catch (ProviderException ex) when (ex.Busy && attempt < RetryDelays.Length)
            {
                await Task.Delay(RetryDelays[attempt], ct);
            }
        }
    }

    private async Task<string> SendOnceAsync(string apiKey, string instructions, string text, CancellationToken ct)
    {
        var model = Uri.EscapeDataString(options.Value.Gemini.Model);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"v1beta/models/{model}:generateContent")
        {
            Content = JsonContent.Create(new
            {
                systemInstruction = new { parts = new[] { new { text = instructions } } },
                contents = new[] { new { role = "user", parts = new[] { new { text } } } }
            })
        };

        // The key goes in a header so it never appears in URLs or request logs.
        if (!request.Headers.TryAddWithoutValidation("x-goog-api-key", apiKey))
        {
            throw new ProviderException("The Gemini API key is not valid.");
        }

        using var json = await ProviderHttp.SendAsync(http, request, "Gemini", ct);
        if (json.RootElement.TryGetProperty("candidates", out var candidates) && candidates.GetArrayLength() > 0
            && candidates[0].TryGetProperty("content", out var content) && content.TryGetProperty("parts", out var parts))
        {
            var output = string.Concat(parts.EnumerateArray()
                .Where(p => p.TryGetProperty("text", out _) && !(p.TryGetProperty("thought", out var t) && t.ValueKind == JsonValueKind.True))
                .Select(p => p.GetProperty("text").GetString()));
            if (!string.IsNullOrWhiteSpace(output)) return output.Trim();
        }

        throw new ProviderException("Gemini returned no text.");
    }
}

public sealed class GeminiProvider(GeminiClient client, IOptions<ProviderOptions> options) : ITextProvider
{
    public ProviderKind Kind => ProviderKind.Gemini;
    public string Description => "Google Gemini free tier (cloud)";
    public bool IsConfigured(ProviderContext context) => !string.IsNullOrWhiteSpace(options.Value.Gemini.ApiKey);

    public Task<string> CompleteAsync(string instructions, string text, ProviderContext context, CancellationToken ct) =>
        client.GenerateAsync(options.Value.Gemini.ApiKey, instructions, text, ct);
}

public sealed class ByokProvider(GeminiClient client) : ITextProvider
{
    public ProviderKind Kind => ProviderKind.Byok;
    public string Description => "Your own Gemini key (cloud)";
    public bool IsConfigured(ProviderContext context) => !string.IsNullOrWhiteSpace(context.UserGeminiKey);

    public Task<string> CompleteAsync(string instructions, string text, ProviderContext context, CancellationToken ct) =>
        client.GenerateAsync(context.UserGeminiKey!.Trim(), instructions, text, ct);
}

public sealed partial class OllamaProvider(HttpClient http, IOptions<ProviderOptions> options) : ITextProvider
{
    public ProviderKind Kind => ProviderKind.Ollama;
    public string Description => "Ollama (runs on the server machine, offline)";
    public bool IsConfigured(ProviderContext context) => options.Value.Ollama.Enabled;

    [GeneratedRegex(@"<think>.*?</think>", RegexOptions.Singleline)]
    private static partial Regex Thinking();

    public async Task<string> CompleteAsync(string instructions, string text, ProviderContext context, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/chat")
        {
            Content = JsonContent.Create(new
            {
                model = options.Value.Ollama.Model,
                stream = false,
                messages = new[] { new { role = "system", content = instructions }, new { role = "user", content = text } }
            })
        };

        using var json = await ProviderHttp.SendAsync(http, request, "Ollama", ct);
        if (json.RootElement.TryGetProperty("message", out var message) && message.TryGetProperty("content", out var content))
        {
            var output = Thinking().Replace(content.GetString() ?? "", "").Trim();
            if (output.Length > 0) return output;
        }

        throw new ProviderException("Ollama returned no text.");
    }
}

internal static class ProviderHttp
{
    public static async Task<JsonDocument> SendAsync(HttpClient http, HttpRequestMessage request, string name, CancellationToken ct)
    {
        try
        {
            using var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                var limited = response.StatusCode == HttpStatusCode.TooManyRequests;
                var busy = response.StatusCode == HttpStatusCode.ServiceUnavailable;
                throw new ProviderException(
                    limited ? $"{name} rate limit reached."
                        : busy ? $"{name} is busy right now. Try again in a moment."
                        : $"{name} returned HTTP {(int)response.StatusCode}.",
                    limited,
                    busy);
            }

            return await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        }
        catch (HttpRequestException)
        {
            throw new ProviderException($"{name} is unreachable.");
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new ProviderException($"{name} timed out.");
        }
        catch (JsonException)
        {
            throw new ProviderException($"{name} sent an unreadable response.");
        }
    }
}
