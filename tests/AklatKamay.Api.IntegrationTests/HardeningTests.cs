using System.Net;
using System.Net.Http.Json;
using AklatKamay.Shared.Common;
using AklatKamay.Shared.Contracts;

namespace AklatKamay.Api.IntegrationTests;

public sealed class HardeningTests
{
    private sealed class Tight : ApiFactory
    {
        protected override int SignUpsPerHour => 2;
        protected override int AiRequestsPerDay => 2;
    }

    private static Task<HttpResponseMessage> Register(HttpClient client, string password = "a-long-enough-one", string website = "", string? email = null) =>
        client.PostAsJsonAsync(ApiRoutes.Register,
            new RegisterRequest { Name = "X", Email = email ?? ApiFactory.NewEmail(), Password = password, Website = website }, AppJson.Options);

    [Fact]
    public async Task Pages_carry_security_headers()
    {
        using var factory = new ApiFactory();

        var response = await factory.CreateClient().GetAsync("/api/auth/me");

        Assert.Contains("frame-ancestors 'none'", response.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
    }

    [Theory]
    [InlineData("password123")]
    [InlineData("aaaaaaaaaa")]
    public async Task Guessable_passwords_are_refused(string password)
    {
        using var factory = new ApiFactory();

        Assert.Equal(HttpStatusCode.BadRequest, (await Register(factory.CreateClient(), password)).StatusCode);
    }

    [Fact]
    public async Task A_filled_hidden_field_stops_a_bot()
    {
        using var factory = new ApiFactory();

        Assert.Equal(HttpStatusCode.BadRequest, (await Register(factory.CreateClient(), website: "http://spam")).StatusCode);
    }

    [Fact]
    public async Task One_address_cannot_sign_up_endlessly()
    {
        using var factory = new Tight();
        var client = factory.CreateClient();

        await Register(client);
        await Register(client);

        Assert.Equal(HttpStatusCode.TooManyRequests, (await Register(client)).StatusCode);
    }

    [Fact]
    public async Task One_account_has_a_daily_ai_limit()
    {
        using var factory = new Tight();
        var client = factory.SignedInClient();
        HttpStatusCode last = default;

        for (var i = 0; i < 3; i++)
            last = (await client.PostAsJsonAsync(ApiRoutes.Paraphrase, new ParaphraseRequest { Text = "hello there" }, AppJson.Options)).StatusCode;

        Assert.Equal(HttpStatusCode.TooManyRequests, last);
    }

    [Fact]
    public async Task With_email_set_up_the_address_must_be_confirmed_first()
    {
        using var factory = new ApiFactory();
        factory.Email.IsConfigured = true;
        var client = factory.CreateClient();
        var login = new LoginRequest { Email = "new@test.local", Password = "a-long-enough-one" };

        var created = await (await Register(client, email: login.Email)).Read<RegisterResultDto>();
        var early = await client.PostAsJsonAsync(ApiRoutes.Login, login, AppJson.Options);
        var sent = Assert.Single(factory.Email.Sent);
        Assert.Equal(login.Email, sent.To);
        var confirm = await client.PostAsJsonAsync(ApiRoutes.ConfirmEmail,
            new ConfirmEmailRequest { Email = sent.To, Code = sent.Code }, AppJson.Options);
        var later = await client.PostAsJsonAsync(ApiRoutes.Login, login, AppJson.Options);

        Assert.True(created.Value!.MustConfirmEmail);
        Assert.Null(created.Value.User);
        Assert.Equal(HttpStatusCode.BadRequest, early.StatusCode);
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);
        Assert.Equal(HttpStatusCode.OK, later.StatusCode);
    }
}
