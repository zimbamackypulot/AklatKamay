using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using AklatKamay.Shared.Common;
using AklatKamay.Shared.Contracts;
using Microsoft.AspNetCore.Components.Authorization;

namespace AklatKamay.Client.Services;

public interface IAccountApi
{
    Task<UserDto?> MeAsync();
    /// <summary>Null when the server has the picture check switched off.</summary>
    Task<CaptchaDto?> CaptchaAsync();
    Task<Result<TwoStepSetupDto>> SetupTwoStepAsync();
    Task<Result<string[]>> EnableTwoStepAsync(TwoStepCodeRequest request);
    Task<Result<bool>> DisableTwoStepAsync(DeleteAccountRequest request);
    Task<Result<RegisterResultDto>> RegisterAsync(RegisterRequest request);
    Task<Result<bool>> ConfirmEmailAsync(ConfirmEmailRequest request);
    Task<Result<ForgotPasswordDto>> ResendConfirmationAsync(ForgotPasswordRequest request);
    Task<Result<UserDto>> LoginAsync(LoginRequest request);
    Task LogoutAsync();
    Task<Result<ForgotPasswordDto>> ForgotPasswordAsync(ForgotPasswordRequest request);
    Task<Result<bool>> ResetPasswordAsync(ResetPasswordRequest request);
    Task<Result<UserDto>> UpdateProfileAsync(UpdateProfileRequest request);
    Task<Result<bool>> ChangePasswordAsync(ChangePasswordRequest request);
    Task<Result<bool>> DeleteAccountAsync(DeleteAccountRequest request);
    Task<Result<AdminUserDto[]>> UsersAsync();
    Task<Result<AdminDashboardDto>> DashboardAsync();
    Task<Result<bool>> SetDisabledAsync(string id, bool disabled);
    Task<Result<bool>> DeleteUserAsync(string id);
}

public sealed class AccountApi(HttpClient http) : IAccountApi
{
    public async Task<UserDto?> MeAsync() => (await SendAsync<UserDto?>(HttpMethod.Get, ApiRoutes.Me)).Value;

    public async Task<CaptchaDto?> CaptchaAsync() => (await SendAsync<CaptchaDto?>(HttpMethod.Get, ApiRoutes.Captcha)).Value;

    public Task<Result<TwoStepSetupDto>> SetupTwoStepAsync() => SendAsync<TwoStepSetupDto>(HttpMethod.Post, ApiRoutes.TwoStepSetup);

    public Task<Result<string[]>> EnableTwoStepAsync(TwoStepCodeRequest request) => SendAsync<string[]>(HttpMethod.Post, ApiRoutes.TwoStepEnable, request);

    public Task<Result<bool>> DisableTwoStepAsync(DeleteAccountRequest request) => SendAsync<bool>(HttpMethod.Post, ApiRoutes.TwoStepDisable, request);

    public Task<Result<RegisterResultDto>> RegisterAsync(RegisterRequest request) => SendAsync<RegisterResultDto>(HttpMethod.Post, ApiRoutes.Register, request);

    public Task<Result<bool>> ConfirmEmailAsync(ConfirmEmailRequest request) => SendAsync<bool>(HttpMethod.Post, ApiRoutes.ConfirmEmail, request);

    public Task<Result<ForgotPasswordDto>> ResendConfirmationAsync(ForgotPasswordRequest request) =>
        SendAsync<ForgotPasswordDto>(HttpMethod.Post, ApiRoutes.ResendConfirmation, request);

    public Task<Result<UserDto>> LoginAsync(LoginRequest request) => SendAsync<UserDto>(HttpMethod.Post, ApiRoutes.Login, request);

    public Task LogoutAsync() => SendAsync<bool>(HttpMethod.Post, ApiRoutes.Logout);

    public Task<Result<ForgotPasswordDto>> ForgotPasswordAsync(ForgotPasswordRequest request) =>
        SendAsync<ForgotPasswordDto>(HttpMethod.Post, ApiRoutes.ForgotPassword, request);

    public Task<Result<bool>> ResetPasswordAsync(ResetPasswordRequest request) => SendAsync<bool>(HttpMethod.Post, ApiRoutes.ResetPassword, request);

    public Task<Result<UserDto>> UpdateProfileAsync(UpdateProfileRequest request) => SendAsync<UserDto>(HttpMethod.Post, ApiRoutes.Profile, request);

    public Task<Result<bool>> ChangePasswordAsync(ChangePasswordRequest request) => SendAsync<bool>(HttpMethod.Post, ApiRoutes.ChangePassword, request);

    public Task<Result<bool>> DeleteAccountAsync(DeleteAccountRequest request) => SendAsync<bool>(HttpMethod.Post, ApiRoutes.DeleteAccount, request);

    public Task<Result<AdminDashboardDto>> DashboardAsync() => SendAsync<AdminDashboardDto>(HttpMethod.Get, ApiRoutes.AdminDashboard);

    public Task<Result<AdminUserDto[]>> UsersAsync() => SendAsync<AdminUserDto[]>(HttpMethod.Get, ApiRoutes.AdminUsers);

    public Task<Result<bool>> SetDisabledAsync(string id, bool disabled) =>
        SendAsync<bool>(HttpMethod.Post, $"{ApiRoutes.AdminUsers}/{Uri.EscapeDataString(id)}/{(disabled ? "disable" : "enable")}");

    public Task<Result<bool>> DeleteUserAsync(string id) => SendAsync<bool>(HttpMethod.Delete, $"{ApiRoutes.AdminUsers}/{Uri.EscapeDataString(id)}");

    private async Task<Result<T>> SendAsync<T>(HttpMethod method, string route, object? body = null)
    {
        using var request = new HttpRequestMessage(method, route.TrimStart('/'));
        if (body is not null) request.Content = JsonContent.Create(body, body.GetType(), options: AppJson.Options);
        request.Headers.Add(ApiHeaders.Client, "1");

        try
        {
            using var response = await http.SendAsync(request);
            if (response.StatusCode == HttpStatusCode.Unauthorized)
                return Result<T>.Fail("Your session has ended. Log in again.");
            if (response.StatusCode == HttpStatusCode.TooManyRequests && response.Content.Headers.ContentType is null)
                return Result<T>.Fail("Too many tries. Wait a while and try again.", ErrorKind.RateLimited);
            if (response.StatusCode == HttpStatusCode.Forbidden)
                return Result<T>.Fail("You don't have access to that.");
            var result = await response.Content.ReadFromJsonAsync<Result<T>>(AppJson.Options);
            return result ?? Result<T>.Fail("The server sent an empty reply.", ErrorKind.Unexpected);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException or NotSupportedException)
        {
            return Result<T>.Fail("Could not reach the server. Check your connection and try again.", ErrorKind.Unexpected);
        }
    }
}

/// <summary>What the pages show. The server checks every request itself.</summary>
public sealed class AccountStateProvider(IAccountApi account) : AuthenticationStateProvider
{
    private Task<AuthenticationState>? _state;

    public override Task<AuthenticationState> GetAuthenticationStateAsync() => _state ??= LoadAsync();

    public void Refresh()
    {
        _state = null;
        NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());
    }

    private async Task<AuthenticationState> LoadAsync()
    {
        var user = await account.MeAsync();
        if (user is null) return new(new ClaimsPrincipal(new ClaimsIdentity()));

        List<Claim> claims = [new(ClaimTypes.Name, user.Name), new(ClaimTypes.Email, user.Email)];
        if (user.IsAdmin) claims.Add(new(ClaimTypes.Role, AccountRules.AdminRole));
        return new(new ClaimsPrincipal(new ClaimsIdentity(claims, "cookie")));
    }
}

public static class ReturnUrl
{
    /// <summary>Only pages inside this app, so a crafted link cannot send someone elsewhere after login.</summary>
    public static string? Safe(string? url) =>
        url is not null && System.Text.RegularExpressions.Regex.IsMatch(url, @"^(app|pdf|writing|images|account|admin)($|[/?#])") ? url : null;
}
