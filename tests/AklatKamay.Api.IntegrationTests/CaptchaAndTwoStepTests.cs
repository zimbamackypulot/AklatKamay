using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using AklatKamay.Api.Services;
using AklatKamay.Shared.Common;
using AklatKamay.Shared.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace AklatKamay.Api.IntegrationTests;

public sealed class CaptchaAndTwoStepTests
{
    private sealed class Checked : ApiFactory
    {
        protected override bool Captcha => true;
        public CaptchaService Service => Services.GetRequiredService<CaptchaService>();
    }

    private static Task<HttpResponseMessage> Post<T>(HttpClient client, string route, T body) =>
        client.PostAsJsonAsync(route, body, AppJson.Options);

    private static RegisterRequest Person(string id = "", string answer = "") =>
        new() { Name = "X", Email = ApiFactory.NewEmail(), Password = ApiFactory.Password, CaptchaId = id, CaptchaAnswer = answer };

    [Fact]
    public async Task Signing_up_needs_the_right_digits_and_a_picture_works_once()
    {
        using var factory = new Checked();
        var client = factory.CreateClient();
        var (challenge, code) = await factory.Service.CreateAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await Post(client, ApiRoutes.Register, Person())).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Post(client, ApiRoutes.Register, Person(challenge.Id, code))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(client, ApiRoutes.Register, Person(challenge.Id, code))).StatusCode);
    }

    [Fact]
    public async Task The_picture_is_sent_as_pixels_only()
    {
        using var factory = new Checked();

        var response = await factory.CreateClient().GetFromJsonAsync<Result<CaptchaDto>>(ApiRoutes.Captcha, AppJson.Options);

        Assert.StartsWith("data:image/png;base64,", response!.Value!.Image);
        var png = Convert.FromBase64String(response.Value.Image.Split(',')[1]);
        Assert.Equal([137, 80, 78, 71], png.Take(4).Select(b => (int)b));
    }

    [Fact]
    public async Task Login_asks_for_the_digits_after_two_wrong_tries()
    {
        using var factory = new Checked();
        var client = factory.CreateClient();
        var wrong = new LoginRequest { Email = "nobody@test.local", Password = "wrong-password" };

        await Post(client, ApiRoutes.Login, wrong);
        await Post(client, ApiRoutes.Login, wrong);
        var third = await (await Post(client, ApiRoutes.Login, wrong)).Read<UserDto>();

        Assert.Contains("digits", third.Error);
    }

    [Fact]
    public async Task With_two_step_login_the_password_alone_is_not_enough()
    {
        using var factory = new ApiFactory();
        var client = factory.SignedInClient("two@test.local");
        var setup = (await (await client.PostAsync(ApiRoutes.TwoStepSetup, null)).Read<TwoStepSetupDto>()).Value!;
        var recovery = (await (await Post(client, ApiRoutes.TwoStepEnable, new TwoStepCodeRequest { Code = Totp(setup.Key) })).Read<string[]>()).Value!;
        var login = new LoginRequest { Email = "two@test.local", Password = ApiFactory.Password };
        var other = factory.CreateClient();

        Assert.Equal(HttpStatusCode.BadRequest, (await Post(other, ApiRoutes.Login, login)).StatusCode);
        login.Code = "000000";
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(other, ApiRoutes.Login, login)).StatusCode);
        login.Code = Totp(setup.Key);
        Assert.Equal(HttpStatusCode.OK, (await Post(other, ApiRoutes.Login, login)).StatusCode);

        login.Code = recovery[0];
        Assert.Equal(HttpStatusCode.OK, (await Post(factory.CreateClient(), ApiRoutes.Login, login)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(factory.CreateClient(), ApiRoutes.Login, login)).StatusCode);
        // The key cannot be read back once it is on.
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync(ApiRoutes.TwoStepSetup, null)).StatusCode);
    }

    /// <summary>What an authenticator app would show right now (RFC 6238).</summary>
    private static string Totp(string base32)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var key = new List<byte>();
        int buffer = 0, bits = 0;
        foreach (var c in base32)
        {
            buffer = (buffer << 5) | alphabet.IndexOf(c);
            if ((bits += 5) >= 8) key.Add((byte)(buffer >> (bits -= 8)));
        }

        var counter = new byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counter, DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30);
        var hash = HMACSHA1.HashData(key.ToArray(), counter);
        var offset = hash[^1] & 0xf;
        return ((BinaryPrimitives.ReadInt32BigEndian(hash.AsSpan(offset)) & 0x7fffffff) % 1_000_000).ToString("D6");
    }
}
