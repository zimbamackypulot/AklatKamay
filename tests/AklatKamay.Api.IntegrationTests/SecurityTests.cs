using System.Net;
using System.Net.Http.Json;
using AklatKamay.Shared.Common;
using AklatKamay.Shared.Contracts;

namespace AklatKamay.Api.IntegrationTests;

public sealed class SecurityTests
{
    private sealed class Limited : ApiFactory
    {
        protected override int RequestsPerMinute => 2;
    }

    [Fact]
    public async Task Rate_limit_returns_429()
    {
        using var factory = new Limited();
        var client = factory.SignedInClient();
        HttpStatusCode last = default;

        for (var i = 0; i < 3; i++) last = (await client.PostFiles(ApiRoutes.PdfInspect, [TestFiles.Pdf(1)])).StatusCode;

        Assert.Equal(HttpStatusCode.TooManyRequests, last);
    }

    [Fact]
    public async Task Feedback_honeypot_is_accepted_silently()
    {
        using var factory = new ApiFactory();

        var response = await factory.CreateClient().PostAsJsonAsync(
            ApiRoutes.Feedback, new ContactFormDto { Message = "spam", BotCheck = "x" }, AppJson.Options);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Unknown_api_paths_are_404()
    {
        using var factory = new ApiFactory();

        Assert.Equal(HttpStatusCode.NotFound, (await factory.CreateClient().GetAsync("/api/nope")).StatusCode);
    }
}
