using System.Net;
using System.Text.Json;
using AklatKamay.Api.Infrastructure;
using AklatKamay.Api.Services;
using AklatKamay.Shared.Common;
using AklatKamay.Shared.Contracts;
using Microsoft.Extensions.Options;

namespace AklatKamay.UnitTests;

public class Web3FormsServiceTests
{
    private static Web3FormsService Service(StubHandler handler, string key = "test-key") =>
        new(new HttpClient(handler), Options.Create(new Web3FormsOptions { AccessKey = key }));

    private static ContactFormDto Bug() => new() { Type = FeedbackType.BugReport, Message = "The merge button broke." };

    [Fact]
    public async Task Sends_the_access_key_and_a_tagged_subject()
    {
        var handler = new StubHandler(HttpStatusCode.OK, """{"success":true}""");

        var result = await Service(handler).SendFeedbackAsync(Bug(), default);

        Assert.True(result.IsSuccess);
        Assert.Equal(Web3FormsPayload.Endpoint, handler.LastUri!.ToString());
        var sent = JsonDocument.Parse(handler.LastBody!).RootElement;
        Assert.Equal("test-key", sent.GetProperty("access_key").GetString());
        Assert.StartsWith("[AklatKamay][BUG]", sent.GetProperty("subject").GetString());
        Assert.False(sent.TryGetProperty("email", out _));
    }

    [Fact]
    public async Task Honeypot_reports_success_without_sending()
    {
        var handler = new StubHandler(HttpStatusCode.OK, "{}");
        var form = Bug();
        form.BotCheck = "i am a bot";

        var result = await Service(handler).SendFeedbackAsync(form, default);

        Assert.True(result.IsSuccess);
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task Does_not_call_out_without_a_key_or_with_invalid_input()
    {
        var handler = new StubHandler(HttpStatusCode.OK, "{}");

        Assert.Equal(ErrorKind.ProviderUnavailable, (await Service(handler, "").SendFeedbackAsync(Bug(), default)).Kind);
        Assert.Equal(ErrorKind.Validation, (await Service(handler).SendFeedbackAsync(new ContactFormDto(), default)).Kind);
        Assert.Equal(0, handler.Calls);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, """{"success":false}""", ErrorKind.ProviderUnavailable)]
    [InlineData(HttpStatusCode.Forbidden, "{}", ErrorKind.ProviderUnavailable)]
    [InlineData(HttpStatusCode.TooManyRequests, "{}", ErrorKind.RateLimited)]
    [InlineData(HttpStatusCode.OK, "<html>", ErrorKind.ProviderUnavailable)]
    public async Task Maps_failures(HttpStatusCode status, string body, ErrorKind expected)
    {
        var result = await Service(new StubHandler(status, body)).SendFeedbackAsync(Bug(), default);

        Assert.False(result.IsSuccess);
        Assert.Equal(expected, result.Kind);
    }

    [Fact]
    public async Task Admin_alerts_use_the_alert_tag()
    {
        var handler = new StubHandler(HttpStatusCode.OK, """{"success":true}""");

        await Service(handler).SendAdminAlertAsync("Provider fallback", "Gemini to Ollama.", default);

        Assert.Contains("[ALERT] Provider fallback", handler.LastBody);
    }
}
