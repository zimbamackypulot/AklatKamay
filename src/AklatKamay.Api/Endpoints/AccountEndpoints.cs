using System.Security.Claims;
using AklatKamay.Api.Data;
using AklatKamay.Api.Infrastructure;
using AklatKamay.Api.Services;
using AklatKamay.Shared.Common;
using AklatKamay.Shared.Contracts;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AklatKamay.Api.Endpoints;

public static class AccountEndpoints
{
    private const string BadLogin = "The email or password is wrong.";
    private const string BadCaptcha = "Type the digits shown in the picture.";
    private const string BadCode = "That code is wrong or has expired. You can ask for a new one.";

    public static void MapAccountEndpoints(this IEndpointRouteBuilder app, string authPolicy)
    {
        var open = app.MapGroup("").RequireRateLimiting(authPolicy);
        open.MapPost(ApiRoutes.Register, RegisterAsync);
        open.MapPost(ApiRoutes.ConfirmEmail, ConfirmAsync);
        open.MapPost(ApiRoutes.ResendConfirmation, ResendAsync);
        open.MapPost(ApiRoutes.Login, LoginAsync);
        open.MapPost(ApiRoutes.ForgotPassword, ForgotAsync);
        open.MapPost(ApiRoutes.ResetPassword, ResetAsync);

        app.MapGet(ApiRoutes.Captcha, async (CaptchaService captcha) =>
            ApiResults.Ok<CaptchaDto?>(captcha.Enabled ? (await captcha.CreateAsync()).Challenge : null));

        app.MapGet(ApiRoutes.Me, async (ClaimsPrincipal principal, UserManager<AppUser> users) =>
        {
            var user = await users.GetUserAsync(principal);
            return user is null || user.IsDisabled ? ApiResults.Ok<UserDto?>(null) : ApiResults.Ok<UserDto?>(await ToDto(user, users));
        });

        app.MapPost(ApiRoutes.Logout, async (SignInManager<AppUser> signIn) =>
        {
            await signIn.SignOutAsync();
            return ApiResults.Ok(true);
        });

        var mine = app.MapGroup("").RequireAuthorization().RequireRateLimiting(authPolicy);
        mine.MapPost(ApiRoutes.Profile, ProfileAsync);
        mine.MapPost(ApiRoutes.ChangePassword, ChangePasswordAsync);
        mine.MapPost(ApiRoutes.DeleteAccount, DeleteAsync);
        mine.MapPost(ApiRoutes.TwoStepSetup, SetupTwoStepAsync);
        mine.MapPost(ApiRoutes.TwoStepEnable, EnableTwoStepAsync);
        mine.MapPost(ApiRoutes.TwoStepDisable, DisableTwoStepAsync);

        app.MapGet(ApiRoutes.AdminDashboard, DashboardAsync).RequireAuthorization(AccountSetup.AdminPolicy);

        var admin = app.MapGroup(ApiRoutes.AdminUsers).RequireAuthorization(AccountSetup.AdminPolicy);
        admin.MapGet("", ListUsersAsync);
        admin.MapPost("/{id}/disable", (string id, UserManager<AppUser> users) => SetDisabledAsync(id, true, users));
        admin.MapPost("/{id}/enable", (string id, UserManager<AppUser> users) => SetDisabledAsync(id, false, users));
        admin.MapDelete("/{id}", RemoveUserAsync);
    }

    private static async Task<IResult> RegisterAsync(
        RegisterRequest body, UserManager<AppUser> users, SignInManager<AppUser> signIn, IOptions<AdminOptions> admin,
        IAccountEmail email, EmailCodes codes, CaptchaService captcha, TimeProvider time, CancellationToken ct)
    {
        if (Validation.FirstError(body) is { } error) return ApiResults.Fail<RegisterResultDto>(error);
        if (!await captcha.SolveAsync(body.CaptchaId, body.CaptchaAnswer)) return ApiResults.Fail<RegisterResultDto>(BadCaptcha);
        if (body.Website.Length > 0) return ApiResults.Fail<RegisterResultDto>("That account could not be created.");
        var address = body.Email.Trim();
        // The admin address is reserved even before the admin account exists.
        if (string.Equals(address, admin.Value.Email, StringComparison.OrdinalIgnoreCase) || await users.FindByEmailAsync(address) is not null)
            return ApiResults.Fail<RegisterResultDto>("That email can't be used. If you already have an account, log in.");

        var user = new AppUser { UserName = address, Email = address, Name = body.Name.Trim(), CreatedAt = time.GetUtcNow() };
        var created = await users.CreateAsync(user, body.Password);
        if (!created.Succeeded) return ApiResults.Fail<RegisterResultDto>(created.Errors.First().Description);

        // With email set up, nobody gets in until they prove the address is theirs.
        if (email.IsConfigured)
        {
            await SendConfirmationAsync(user, email, codes, ct);
            return ApiResults.Ok(new RegisterResultDto(null, true));
        }

        await signIn.SignInAsync(user, isPersistent: false);
        return ApiResults.Ok(new RegisterResultDto(await ToDto(user, users), false));
    }

    private static async Task SendConfirmationAsync(AppUser user, IAccountEmail email, EmailCodes codes, CancellationToken ct)
    {
        if (await codes.IssueAsync(EmailCodes.Confirm, user.Email!) is { } code) await email.SendConfirmationAsync(user.Email!, code, ct);
    }

    private static async Task<IResult> ConfirmAsync(ConfirmEmailRequest body, UserManager<AppUser> users, EmailCodes codes)
    {
        if (Validation.FirstError(body) is { } error) return ApiResults.Fail<bool>(error);
        if (!await codes.CheckAsync(EmailCodes.Confirm, body.Email, body.Code)) return ApiResults.Fail<bool>(BadCode);
        var user = await users.FindByEmailAsync(body.Email.Trim());
        if (user is null) return ApiResults.Fail<bool>(BadCode);

        user.EmailConfirmed = true;
        await users.UpdateAsync(user);
        await codes.UseAsync(EmailCodes.Confirm, body.Email);
        return ApiResults.Ok(true);
    }

    /// <summary>Answers the same way whether or not the account exists.</summary>
    private static async Task<IResult> ResendAsync(
        ForgotPasswordRequest body, UserManager<AppUser> users, IAccountEmail email, EmailCodes codes, CancellationToken ct)
    {
        if (Validation.FirstError(body) is { } error) return ApiResults.Fail<ForgotPasswordDto>(error);
        var user = await users.FindByEmailAsync(body.Email.Trim());
        if (user is { IsDisabled: false, EmailConfirmed: false }) await SendConfirmationAsync(user, email, codes, ct);
        return ApiResults.Ok(new ForgotPasswordDto(email.IsConfigured));
    }

    private static async Task<IResult> LoginAsync(
        LoginRequest body, UserManager<AppUser> users, SignInManager<AppUser> signIn, IAccountEmail email,
        CaptchaService captcha, HttpContext context)
    {
        if (Validation.FirstError(body) is { } error) return ApiResults.Fail<UserDto>(error);
        var client = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        if (await captcha.SuspiciousAsync(client) && !await captcha.SolveAsync(body.CaptchaId, body.CaptchaAnswer))
            return ApiResults.Fail<UserDto>(BadCaptcha);

        var user = await users.FindByEmailAsync(body.Email.Trim());
        if (user is null)
        {
            await captcha.FailedAsync(client);
            return ApiResults.Fail<UserDto>(BadLogin);
        }

        var checkedPassword = await signIn.CheckPasswordSignInAsync(user, body.Password, lockoutOnFailure: true);
        if (checkedPassword.IsLockedOut)
            return ApiResults.Fail<UserDto>("Too many wrong passwords. Wait 5 minutes and try again.", ErrorKind.RateLimited);
        if (!checkedPassword.Succeeded)
        {
            await captcha.FailedAsync(client);
            return ApiResults.Fail<UserDto>(BadLogin);
        }
        // Said only after the password matched, so strangers learn nothing.
        if (user.IsDisabled) return ApiResults.Fail<UserDto>("This account has been disabled. Contact the administrator.");

        if (email.IsConfigured && !user.EmailConfirmed && !await users.IsInRoleAsync(user, AccountRules.AdminRole))
            return ApiResults.Fail<UserDto>("Confirm your email first, using the code we sent you.");

        if (user.TwoFactorEnabled)
        {
            var code = body.Code.Replace(" ", "").Trim();
            if (code.Length == 0) return ApiResults.Fail<UserDto>("Enter the code from your authenticator app.");

            var valid = await users.VerifyTwoFactorTokenAsync(user, users.Options.Tokens.AuthenticatorTokenProvider, code.Replace("-", ""))
                || (await users.RedeemTwoFactorRecoveryCodeAsync(user, code)).Succeeded;
            if (!valid)
            {
                // Wrong codes count towards the lockout, like wrong passwords.
                await users.AccessFailedAsync(user);
                await captcha.FailedAsync(client);
                return ApiResults.Fail<UserDto>("That code is wrong or has expired.");
            }

            await users.ResetAccessFailedCountAsync(user);
        }

        await signIn.SignInAsync(user, body.RememberMe);
        return ApiResults.Ok(await ToDto(user, users));
    }

    private static async Task<IResult> ForgotAsync(
        ForgotPasswordRequest body, UserManager<AppUser> users, IAccountEmail email, EmailCodes codes,
        CaptchaService captcha, CancellationToken ct)
    {
        if (Validation.FirstError(body) is { } error) return ApiResults.Fail<ForgotPasswordDto>(error);
        if (!await captcha.SolveAsync(body.CaptchaId, body.CaptchaAnswer)) return ApiResults.Fail<ForgotPasswordDto>(BadCaptcha);
        // Customers and admins alike: the code only ever goes to the address on the account.
        var user = await users.FindByEmailAsync(body.Email.Trim());
        if (user is { IsDisabled: false } && await codes.IssueAsync(EmailCodes.Reset, user.Email!) is { } code)
            await email.SendPasswordResetAsync(user.Email!, code, ct);

        return ApiResults.Ok(new ForgotPasswordDto(email.IsConfigured));
    }

    private static async Task<IResult> ResetAsync(ResetPasswordRequest body, UserManager<AppUser> users, EmailCodes codes)
    {
        if (Validation.FirstError(body) is { } error) return ApiResults.Fail<bool>(error);
        if (!await codes.CheckAsync(EmailCodes.Reset, body.Email, body.Code)) return ApiResults.Fail<bool>(BadCode);
        var user = await users.FindByEmailAsync(body.Email.Trim());
        if (user is null) return ApiResults.Fail<bool>(BadCode);

        var reset = await users.ResetPasswordAsync(user, await users.GeneratePasswordResetTokenAsync(user), body.Password);
        // A refused password keeps the code, so the person can try a better one.
        if (!reset.Succeeded) return ApiResults.Fail<bool>(reset.Errors.First().Description);
        await codes.UseAsync(EmailCodes.Reset, body.Email);

        user.EmailConfirmed = true;
        await users.UpdateAsync(user);
        await users.SetLockoutEndDateAsync(user, null);
        await users.ResetAccessFailedCountAsync(user);
        return ApiResults.Ok(true);
    }

    private static async Task<IResult> ProfileAsync(
        UpdateProfileRequest body, ClaimsPrincipal principal, UserManager<AppUser> users, SignInManager<AppUser> signIn)
    {
        if (Validation.FirstError(body) is { } error) return ApiResults.Fail<UserDto>(error);
        var user = (await users.GetUserAsync(principal))!;
        user.Name = body.Name.Trim();
        await users.UpdateAsync(user);
        await signIn.RefreshSignInAsync(user);
        return ApiResults.Ok(await ToDto(user, users));
    }

    private static async Task<IResult> ChangePasswordAsync(
        ChangePasswordRequest body, ClaimsPrincipal principal, UserManager<AppUser> users, SignInManager<AppUser> signIn)
    {
        if (Validation.FirstError(body) is { } error) return ApiResults.Fail<bool>(error);
        var user = (await users.GetUserAsync(principal))!;
        var changed = await users.ChangePasswordAsync(user, body.CurrentPassword, body.NewPassword);
        if (!changed.Succeeded) return ApiResults.Fail<bool>(changed.Errors.First().Description);
        await signIn.RefreshSignInAsync(user);
        return ApiResults.Ok(true);
    }

    private static async Task<IResult> DeleteAsync(
        DeleteAccountRequest body, ClaimsPrincipal principal, UserManager<AppUser> users, SignInManager<AppUser> signIn)
    {
        if (Validation.FirstError(body) is { } error) return ApiResults.Fail<bool>(error);
        var user = (await users.GetUserAsync(principal))!;
        if (await users.IsInRoleAsync(user, AccountRules.AdminRole))
            return ApiResults.Fail<bool>("Admin accounts can't be deleted here.");
        if (!await users.CheckPasswordAsync(user, body.Password)) return ApiResults.Fail<bool>("That password is wrong.");

        await users.DeleteAsync(user);
        await signIn.SignOutAsync();
        return ApiResults.Ok(true);
    }

    private static async Task<IResult> DashboardAsync(
        UserManager<AppUser> users, JobTracker tracker, ITextToolService text, IAccountEmail email, TimeProvider time)
    {
        var all = await AllUsersAsync(users);
        var customers = all.Where(u => !u.IsAdmin).ToArray();
        // A day more than a week, so the browser can group by its own time zone.
        var from = time.GetUtcNow().AddDays(-8);
        var (total, failed, since, tools) = tracker.Usage();

        return ApiResults.Ok(new AdminDashboardDto(
            customers.Length,
            customers.Count(u => u.IsDisabled),
            [.. customers.Where(u => u.CreatedAt >= from).Select(u => u.CreatedAt)],
            [.. customers.Take(5)],
            total,
            failed,
            since,
            tools,
            [.. text.GetProviders(new ProviderContext(null)).Where(p => p.Provider != ProviderKind.Byok)],
            email.IsConfigured));
    }

    private static async Task<IResult> SetupTwoStepAsync(
        ClaimsPrincipal principal, UserManager<AppUser> users, SignInManager<AppUser> signIn)
    {
        var user = (await users.GetUserAsync(principal))!;
        // Never hand out the key of an account that already uses it.
        if (user.TwoFactorEnabled) return ApiResults.Fail<TwoStepSetupDto>("Two-step login is already on.");

        await users.ResetAuthenticatorKeyAsync(user);
        await signIn.RefreshSignInAsync(user);
        var key = (await users.GetAuthenticatorKeyAsync(user))!;
        var uri = $"otpauth://totp/AklatKamay:{Uri.EscapeDataString(user.Email!)}?secret={key}&issuer=AklatKamay&digits=6";
        return ApiResults.Ok(new TwoStepSetupDto(key, uri));
    }

    private static async Task<IResult> EnableTwoStepAsync(
        TwoStepCodeRequest body, ClaimsPrincipal principal, UserManager<AppUser> users, SignInManager<AppUser> signIn)
    {
        if (Validation.FirstError(body) is { } error) return ApiResults.Fail<string[]>(error);
        var user = (await users.GetUserAsync(principal))!;
        if (user.TwoFactorEnabled) return ApiResults.Fail<string[]>("Two-step login is already on.");
        var code = body.Code.Replace(" ", "");
        if (!await users.VerifyTwoFactorTokenAsync(user, users.Options.Tokens.AuthenticatorTokenProvider, code))
            return ApiResults.Fail<string[]>("That code is wrong. Check the time on your phone and try the newest code.");

        await users.SetTwoFactorEnabledAsync(user, true);
        var recovery = await users.GenerateNewTwoFactorRecoveryCodesAsync(user, 8);
        await signIn.RefreshSignInAsync(user);
        return ApiResults.Ok(recovery!.ToArray());
    }

    private static async Task<IResult> DisableTwoStepAsync(
        DeleteAccountRequest body, ClaimsPrincipal principal, UserManager<AppUser> users, SignInManager<AppUser> signIn)
    {
        if (Validation.FirstError(body) is { } error) return ApiResults.Fail<bool>(error);
        var user = (await users.GetUserAsync(principal))!;
        if (!await users.CheckPasswordAsync(user, body.Password)) return ApiResults.Fail<bool>("That password is wrong.");

        await users.SetTwoFactorEnabledAsync(user, false);
        await users.ResetAuthenticatorKeyAsync(user);
        await signIn.RefreshSignInAsync(user);
        return ApiResults.Ok(true);
    }

    private static async Task<IResult> ListUsersAsync(UserManager<AppUser> users) => ApiResults.Ok(await AllUsersAsync(users));

    /// <summary>Newest first.</summary>
    private static async Task<AdminUserDto[]> AllUsersAsync(UserManager<AppUser> users)
    {
        var admins = (await users.GetUsersInRoleAsync(AccountRules.AdminRole)).Select(u => u.Id).ToHashSet();
        // SQLite cannot order by DateTimeOffset, so sorting happens here.
        var list = (await users.Users.AsNoTracking().ToListAsync())
            .OrderByDescending(u => u.CreatedAt)
            .Select(u => new AdminUserDto(u.Id, u.Name, u.Email!, admins.Contains(u.Id), u.IsDisabled, u.CreatedAt))
            .ToArray();
        return list;
    }

    private static async Task<IResult> SetDisabledAsync(string id, bool disabled, UserManager<AppUser> users)
    {
        var (user, failure) = await CustomerAsync(id, users);
        if (user is null) return failure!;
        user.IsDisabled = disabled;
        await users.UpdateAsync(user);
        if (disabled) await users.UpdateSecurityStampAsync(user);
        return ApiResults.Ok(true);
    }

    private static async Task<IResult> RemoveUserAsync(string id, UserManager<AppUser> users)
    {
        var (user, failure) = await CustomerAsync(id, users);
        if (user is null) return failure!;
        await users.DeleteAsync(user);
        return ApiResults.Ok(true);
    }

    /// <summary>Admins can manage customers, but not themselves or each other.</summary>
    private static async Task<(AppUser? User, IResult? Failure)> CustomerAsync(string id, UserManager<AppUser> users)
    {
        var user = await users.FindByIdAsync(id);
        if (user is null) return (null, ApiResults.Fail<bool>("That user no longer exists.", ErrorKind.NotFound));
        return await users.IsInRoleAsync(user, AccountRules.AdminRole)
            ? (null, ApiResults.Fail<bool>("Admin accounts can't be changed here."))
            : (user, null);
    }

    private static async Task<UserDto> ToDto(AppUser user, UserManager<AppUser> users) =>
        new(user.Name, user.Email!, await users.IsInRoleAsync(user, AccountRules.AdminRole), user.TwoFactorEnabled);
}
