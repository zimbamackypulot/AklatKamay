using System.Net;
using AklatKamay.Api.Infrastructure;
using AklatKamay.Api.Services;
using AklatKamay.Shared.Common;
using AklatKamay.Shared.Contracts;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AklatKamay.UnitTests;

public class TextToolServiceTests
{
    private sealed class FakeProvider(ProviderKind kind, Func<string> reply, bool configured = true) : ITextProvider
    {
        public int Calls { get; private set; }
        public ProviderKind Kind => kind;
        public string Description => kind.ToString();
        public bool IsConfigured(ProviderContext context) => configured;

        public Task<string> CompleteAsync(string instructions, string text, ProviderContext context, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(reply());
        }
    }

    private sealed class Events : IProviderEvents
    {
        public List<string> Log { get; } = [];
        public Task FallbackAsync(ProviderKind from, ProviderKind to) { Log.Add($"fallback {from}>{to}"); return Task.CompletedTask; }
        public Task RateLimitedAsync(ProviderKind provider) { Log.Add($"limited {provider}"); return Task.CompletedTask; }
    }

    private readonly Events _events = new();
    private static readonly ProviderContext NoKey = new((string?)null);

    private TextToolService Service(params ITextProvider[] providers) =>
        new(providers, Options.Create(new ProviderOptions()), _events, NullLogger<TextToolService>.Instance);

    private static string RateLimited() => throw new ProviderException("Gemini rate limit reached.", rateLimited: true);

    [Fact]
    public async Task Falls_back_to_the_next_provider_and_reports_it()
    {
        var service = Service(
            new FakeProvider(ProviderKind.Gemini, RateLimited),
            new FakeProvider(ProviderKind.Ollama, () => "local answer"));

        var result = await service.ParaphraseAsync(new ParaphraseRequest { Text = "hi" }, NoKey, default);

        Assert.Equal(new TextResultDto("local answer", ProviderKind.Ollama, true), result.Value);
        Assert.Equal(["limited Gemini", "fallback Gemini>Ollama"], _events.Log);
    }

    [Fact]
    public async Task Choosing_the_local_provider_never_sends_text_to_the_cloud()
    {
        var cloud = new FakeProvider(ProviderKind.Gemini, () => "cloud");
        var local = new FakeProvider(ProviderKind.Ollama, () => throw new ProviderException("Ollama is unreachable."));

        var result = await Service(cloud, local)
            .SummarizeAsync(new SummarizeRequest { Text = "secret", Provider = ProviderKind.Ollama }, NoKey, default);

        Assert.False(result.IsSuccess);
        Assert.Equal(0, cloud.Calls);
    }

    [Fact]
    public async Task Skips_unconfigured_providers_without_calling_it_a_fallback()
    {
        var service = Service(
            new FakeProvider(ProviderKind.Gemini, () => "unused", configured: false),
            new FakeProvider(ProviderKind.Ollama, () => "local"));

        var result = await service.ParaphraseAsync(new ParaphraseRequest { Text = "hi" }, NoKey, default);

        Assert.False(result.Value!.UsedFallback);
        Assert.Empty(_events.Log);
    }

    [Fact]
    public async Task Ai_check_refuses_text_too_short_to_judge()
    {
        var provider = new FakeProvider(ProviderKind.Gemini, () => "guess");

        var result = await Service(provider).DetectAsync(new DetectRequest { Text = "too short" }, NoKey, default);

        Assert.Equal(ErrorKind.Validation, result.Kind);
        Assert.Equal(0, provider.Calls);
    }

    [Fact]
    public async Task Fails_clearly_when_nothing_is_configured()
    {
        var result = await Service().ParaphraseAsync(new ParaphraseRequest { Text = "hi" }, NoKey, default);

        Assert.Equal(ErrorKind.ProviderUnavailable, result.Kind);
    }

    [Fact]
    public async Task Reads_grammar_json_wrapped_in_a_code_fence()
    {
        var reply = """
            ```json
            {"correctedText":"I have a dog.","issues":[{"original":"has","suggestion":"have","explanation":"agreement"}]}
            ```
            """;

        var result = await Service(new FakeProvider(ProviderKind.Gemini, () => reply))
            .CheckGrammarAsync(new GrammarRequest { Text = "I has a dog." }, NoKey, default);

        Assert.Equal("I have a dog.", result.Value!.CorrectedText);
        Assert.Equal("have", Assert.Single(result.Value.Issues).Suggestion);
    }

    [Fact]
    public async Task Gemini_sends_the_key_in_a_header_not_the_url()
    {
        var handler = new StubHandler(HttpStatusCode.OK, """{"candidates":[{"content":{"parts":[{"text":" done "}]}}]}""");
        var client = new GeminiClient(
            new HttpClient(handler) { BaseAddress = new Uri("https://example.test/") }, Options.Create(new ProviderOptions()));

        var output = await client.GenerateAsync("secret-key", "instructions", "text", default);

        Assert.Equal("done", output);
        Assert.Equal("secret-key", handler.LastRequest!.Headers.GetValues("x-goog-api-key").Single());
        Assert.DoesNotContain("secret-key", handler.LastUri!.ToString());
    }

    private sealed class Flaky(int failures) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var busy = ++Calls <= failures;
            return Task.FromResult(new HttpResponseMessage(busy ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK)
            {
                Content = new StringContent("""{"candidates":[{"content":{"parts":[{"text":"ok"}]}}]}""")
            });
        }
    }

    private static GeminiClient Gemini(HttpMessageHandler handler) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("https://example.test/") }, Options.Create(new ProviderOptions()));

    [Fact]
    public async Task Gemini_retries_when_busy()
    {
        var handler = new Flaky(failures: 1);

        Assert.Equal("ok", await Gemini(handler).GenerateAsync("k", "i", "t", default));
        Assert.Equal(2, handler.Calls);
    }

    [Fact]
    public async Task Gemini_gives_up_after_three_busy_replies()
    {
        var handler = new Flaky(failures: 10);

        var error = await Assert.ThrowsAsync<ProviderException>(() => Gemini(handler).GenerateAsync("k", "i", "t", default));

        Assert.Contains("busy", error.Message);
        Assert.Equal(3, handler.Calls);
    }

    [Fact]
    public async Task Ollama_strips_thinking_and_maps_rate_limits()
    {
        var ok = new StubHandler(HttpStatusCode.OK, """{"message":{"content":"<think>hmm</think>answer"}}""");
        var limited = new StubHandler(HttpStatusCode.TooManyRequests, "{}");
        OllamaProvider Provider(StubHandler h) =>
            new(new HttpClient(h) { BaseAddress = new Uri("http://ollama.test/") }, Options.Create(new ProviderOptions()));

        Assert.Equal("answer", await Provider(ok).CompleteAsync("i", "t", NoKey, default));
        var error = await Assert.ThrowsAsync<ProviderException>(() => Provider(limited).CompleteAsync("i", "t", NoKey, default));
        Assert.True(error.RateLimited);
    }
}
