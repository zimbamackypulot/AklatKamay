using AklatKamay.Api.Data;
using Microsoft.AspNetCore.Identity;

namespace AklatKamay.Api.Infrastructure;

/// <summary>Turns away the passwords that guessing programs try first.</summary>
public sealed class GuessablePasswordValidator : IPasswordValidator<AppUser>
{
    private static readonly HashSet<string> Common = new(StringComparer.OrdinalIgnoreCase)
    {
        "password", "password1", "password123", "12345678", "123456789", "1234567890", "qwerty123", "qwertyuiop",
        "11111111", "00000000", "iloveyou", "iloveyou1", "abc12345", "abcd1234", "admin123", "welcome1",
        "sunshine", "princess", "football", "monkey123", "letmein123", "mahalkita", "aklatkamay"
    };

    public Task<IdentityResult> ValidateAsync(UserManager<AppUser> manager, AppUser user, string? password)
    {
        var name = user.Email?.Split('@')[0] ?? "";
        var guessable = password is null
            || Common.Contains(password)
            || password.Distinct().Count() < 4
            || (name.Length >= 4 && password.Contains(name, StringComparison.OrdinalIgnoreCase));

        return Task.FromResult(guessable
            ? IdentityResult.Failed(new IdentityError
            {
                Code = "GuessablePassword",
                Description = "That password is too easy to guess. Try a few unrelated words."
            })
            : IdentityResult.Success);
    }
}

public static class SecurityHeaders
{
    /// <summary>
    /// The page may only load its own files. 'wasm-unsafe-eval' is what lets Blazor run,
    /// and the Web3Forms address is where the feedback form posts.
    /// </summary>
    public const string ContentPolicy =
        "default-src 'self'; script-src 'self' 'wasm-unsafe-eval'; style-src 'self' 'unsafe-inline'; " +
        "img-src 'self' data: blob:; font-src 'self'; worker-src 'self' blob:; " +
        "connect-src 'self' https://api.web3forms.com; object-src 'none'; base-uri 'self'; " +
        "form-action 'self'; frame-ancestors 'none'";

    public static void UseSecurityHeaders(this WebApplication app) => app.Use((context, next) =>
    {
        var headers = context.Response.Headers;
        headers.XContentTypeOptions = "nosniff";
        headers.XFrameOptions = "DENY";
        headers.ContentSecurityPolicy = ContentPolicy;
        headers["Referrer-Policy"] = "no-referrer";
        headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=()";
        headers["Cross-Origin-Opener-Policy"] = "same-origin";
        if (context.Request.Path.StartsWithSegments("/api")) headers.CacheControl = "no-store";
        return next();
    });
}
