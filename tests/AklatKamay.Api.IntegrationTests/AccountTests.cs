using System.Net;
using System.Net.Http.Json;
using AklatKamay.Shared.Common;
using AklatKamay.Shared.Contracts;

namespace AklatKamay.Api.IntegrationTests;

public sealed class AccountTests : IDisposable
{
    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private static Task<HttpResponseMessage> Post<T>(HttpClient client, string route, T body) =>
        client.PostAsJsonAsync(route, body, AppJson.Options);

    private static async Task<UserDto?> Me(HttpClient client) =>
        (await client.GetFromJsonAsync<Result<UserDto?>>(ApiRoutes.Me, AppJson.Options))!.Value;

    private static Task<HttpResponseMessage> LogIn(HttpClient client, string email, string password = ApiFactory.Password) =>
        Post(client, ApiRoutes.Login, new LoginRequest { Email = email, Password = password });

    [Fact]
    public async Task Register_signs_in_and_logout_signs_out()
    {
        var client = _factory.SignedInClient("ana@test.local");

        Assert.False((await Me(client))!.IsAdmin);
        await client.PostAsync(ApiRoutes.Logout, null);
        Assert.Null(await Me(client));
        Assert.Equal(HttpStatusCode.OK, (await LogIn(client, "ana@test.local")).StatusCode);
    }

    [Fact]
    public async Task Tools_and_admin_pages_are_closed_to_the_wrong_people()
    {
        var visitor = _factory.CreateClient();
        var customer = _factory.SignedInClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.PostFiles(ApiRoutes.PdfCompress, [TestFiles.Pdf(1)])).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.GetAsync(ApiRoutes.Providers)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.GetAsync(ApiRoutes.AdminUsers)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync(ApiRoutes.AdminUsers)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await (await _factory.AdminClient()).GetAsync(ApiRoutes.AdminUsers)).StatusCode);
    }

    [Fact]
    public async Task Writes_without_the_app_header_are_refused()
    {
        var client = _factory.SignedInClient();
        client.DefaultRequestHeaders.Remove(ApiHeaders.Client);

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync(ApiRoutes.Logout, null)).StatusCode);
    }

    [Theory]
    [InlineData(ApiFactory.AdminEmail)]
    [InlineData("taken@test.local")]
    public async Task Taken_and_reserved_emails_cannot_be_registered(string email)
    {
        _factory.SignedInClient("taken@test.local");

        var response = await Post(_factory.CreateClient(), ApiRoutes.Register,
            new RegisterRequest { Name = "X", Email = email, Password = "long-enough-password" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Five_wrong_passwords_lock_the_account()
    {
        _factory.SignedInClient("lock@test.local");
        var client = _factory.CreateClient();

        for (var i = 0; i < 5; i++) await LogIn(client, "lock@test.local", "wrong-password");

        Assert.Equal(HttpStatusCode.TooManyRequests, (await LogIn(client, "lock@test.local")).StatusCode);
    }

    [Theory]
    [InlineData("forgot@test.local", ApiFactory.Password)]
    [InlineData(ApiFactory.AdminEmail, ApiFactory.AdminPassword)]
    public async Task The_code_goes_to_the_account_email_and_works_once(string address, string oldPassword)
    {
        if (address != ApiFactory.AdminEmail) _factory.SignedInClient(address);
        var client = _factory.CreateClient();
        _factory.Email.Sent.Clear();

        await Post(client, ApiRoutes.ForgotPassword, new ForgotPasswordRequest { Email = address });
        var sent = Assert.Single(_factory.Email.Sent);
        Assert.Equal(address, sent.To);
        Assert.Matches("^[0-9]{6}$", sent.Code);
        var reset = new ResetPasswordRequest { Email = address, Code = sent.Code, Password = "password123" };

        // A refused password leaves the code usable.
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(client, ApiRoutes.ResetPassword, reset)).StatusCode);
        reset.Password = "a-brand-new-one-42";
        Assert.Equal(HttpStatusCode.OK, (await Post(client, ApiRoutes.ResetPassword, reset)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(client, ApiRoutes.ResetPassword, reset)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await LogIn(client, address, oldPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LogIn(client, address, reset.Password)).StatusCode);
    }

    [Fact]
    public async Task A_code_stops_working_after_five_wrong_guesses()
    {
        _factory.SignedInClient("guess@test.local");
        var client = _factory.CreateClient();
        _factory.Email.Sent.Clear();
        await Post(client, ApiRoutes.ForgotPassword, new ForgotPasswordRequest { Email = "guess@test.local" });
        var right = _factory.Email.Sent[0].Code;
        var reset = new ResetPasswordRequest { Email = "guess@test.local", Code = right == "000000" ? "111111" : "000000", Password = "a-brand-new-one-42" };

        for (var i = 0; i < 5; i++) await Post(client, ApiRoutes.ResetPassword, reset);
        reset.Code = right;

        Assert.Equal(HttpStatusCode.BadRequest, (await Post(client, ApiRoutes.ResetPassword, reset)).StatusCode);
    }

    [Fact]
    public async Task One_address_gets_at_most_five_codes_an_hour()
    {
        _factory.SignedInClient("flood@test.local");
        var client = _factory.CreateClient();
        _factory.Email.Sent.Clear();

        for (var i = 0; i < 7; i++) await Post(client, ApiRoutes.ForgotPassword, new ForgotPasswordRequest { Email = "flood@test.local" });

        Assert.Equal(5, _factory.Email.Sent.Count);
    }

    [Fact]
    public async Task Forgot_password_answers_the_same_for_unknown_emails()
    {
        var response = await Post(_factory.CreateClient(), ApiRoutes.ForgotPassword, new ForgotPasswordRequest { Email = "nobody@test.local" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(_factory.Email.Sent);
    }

    [Fact]
    public async Task An_admin_can_disable_and_delete_a_customer_but_not_an_admin()
    {
        _factory.SignedInClient("bad@test.local");
        var admin = await _factory.AdminClient();
        var users = (await admin.GetFromJsonAsync<Result<AdminUserDto[]>>(ApiRoutes.AdminUsers, AppJson.Options))!.Value!;
        var customer = users.Single(u => u.Email == "bad@test.local");
        var self = users.Single(u => u.IsAdmin);

        await admin.PostAsync($"{ApiRoutes.AdminUsers}/{customer.Id}/disable", null);
        Assert.Equal(HttpStatusCode.BadRequest, (await LogIn(_factory.CreateClient(), "bad@test.local")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.DeleteAsync($"{ApiRoutes.AdminUsers}/{self.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.DeleteAsync($"{ApiRoutes.AdminUsers}/{customer.Id}")).StatusCode);
    }

    [Fact]
    public async Task The_dashboard_counts_customers_and_jobs_for_admins_only()
    {
        var customer = _factory.SignedInClient("counted@test.local");
        await customer.PostFiles(ApiRoutes.PdfCompress, [TestFiles.Pdf(1)]);

        Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync(ApiRoutes.AdminDashboard)).StatusCode);
        var admin = await _factory.AdminClient();
        _factory.Email.IsConfigured = true;
        var data = (await admin.GetFromJsonAsync<Result<AdminDashboardDto>>(ApiRoutes.AdminDashboard, AppJson.Options))!.Value!;

        Assert.Equal(1, data.Customers);
        Assert.Single(data.RecentSignUps);
        Assert.Equal("counted@test.local", Assert.Single(data.Newest).Email);
        Assert.Equal(new ToolUseDto(JobKind.Compress, 1), Assert.Single(data.Tools));
        Assert.DoesNotContain(data.Providers, p => p.Provider == ProviderKind.Byok);
        Assert.True(data.EmailConfigured);
    }

    [Fact]
    public async Task Deleting_your_own_account_needs_your_password()
    {
        var client = _factory.SignedInClient("bye@test.local");

        var wrong = await Post(client, ApiRoutes.DeleteAccount, new DeleteAccountRequest { Password = "not-the-password" });
        var right = await Post(client, ApiRoutes.DeleteAccount, new DeleteAccountRequest { Password = ApiFactory.Password });

        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.OK, right.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await LogIn(client, "bye@test.local")).StatusCode);
    }
}
