using System.ComponentModel.DataAnnotations;

namespace AklatKamay.Shared.Contracts;

public static class AccountRules
{
    public const int MinPassword = 8;
    public const int MaxPassword = 100;
    public const string AdminRole = "admin";
}

public sealed class RegisterRequest
{
    [Required(ErrorMessage = "Enter your name."), StringLength(80)]
    public string Name { get; set; } = "";

    [Required(ErrorMessage = "Enter your email."), EmailAddress(ErrorMessage = "Enter a valid email."), StringLength(254)]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "Enter a password."), StringLength(AccountRules.MaxPassword, MinimumLength = AccountRules.MinPassword, ErrorMessage = "Use at least 8 characters.")]
    public string Password { get; set; } = "";

    /// <summary>Hidden from people; only form-filling bots put something here.</summary>
    public string Website { get; set; } = "";

    public string CaptchaId { get; set; } = "";
    public string CaptchaAnswer { get; set; } = "";
}

public sealed record RegisterResultDto(UserDto? User, bool MustConfirmEmail);

public sealed class ConfirmEmailRequest
{
    [Required, StringLength(254)]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "Enter the 6-digit code."), StringLength(12)]
    public string Code { get; set; } = "";
}

public sealed class LoginRequest
{
    [Required(ErrorMessage = "Enter your email."), StringLength(254)]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "Enter your password."), StringLength(AccountRules.MaxPassword)]
    public string Password { get; set; } = "";

    public bool RememberMe { get; set; }

    /// <summary>Authenticator or recovery code, for accounts with two-step login.</summary>
    [StringLength(32)]
    public string Code { get; set; } = "";

    public string CaptchaId { get; set; } = "";
    public string CaptchaAnswer { get; set; } = "";
}

public sealed class ForgotPasswordRequest
{
    [Required(ErrorMessage = "Enter your email."), EmailAddress(ErrorMessage = "Enter a valid email."), StringLength(254)]
    public string Email { get; set; } = "";

    public string CaptchaId { get; set; } = "";
    public string CaptchaAnswer { get; set; } = "";
}

public sealed class ResetPasswordRequest
{
    [Required, StringLength(254)]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "Enter the 6-digit code."), StringLength(12)]
    public string Code { get; set; } = "";

    [Required(ErrorMessage = "Enter a new password."), StringLength(AccountRules.MaxPassword, MinimumLength = AccountRules.MinPassword, ErrorMessage = "Use at least 8 characters.")]
    public string Password { get; set; } = "";
}

public sealed class UpdateProfileRequest
{
    [Required(ErrorMessage = "Enter your name."), StringLength(80)]
    public string Name { get; set; } = "";
}

public sealed class ChangePasswordRequest
{
    [Required(ErrorMessage = "Enter your current password."), StringLength(AccountRules.MaxPassword)]
    public string CurrentPassword { get; set; } = "";

    [Required(ErrorMessage = "Enter a new password."), StringLength(AccountRules.MaxPassword, MinimumLength = AccountRules.MinPassword, ErrorMessage = "Use at least 8 characters.")]
    public string NewPassword { get; set; } = "";
}

public sealed class DeleteAccountRequest
{
    [Required(ErrorMessage = "Enter your password."), StringLength(AccountRules.MaxPassword)]
    public string Password { get; set; } = "";
}

public sealed record UserDto(string Name, string Email, bool IsAdmin, bool TwoStep = false);

/// <summary>Image is a data URI. The answer stays on the server.</summary>
public sealed record CaptchaDto(string Id, string Image);

public sealed record TwoStepSetupDto(string Key, string Uri);

public sealed class TwoStepCodeRequest
{
    [Required(ErrorMessage = "Enter the 6-digit code."), StringLength(12)]
    public string Code { get; set; } = "";
}

public sealed record AdminUserDto(string Id, string Name, string Email, bool IsAdmin, bool IsDisabled, DateTimeOffset CreatedAt);

/// <summary>Says nothing about whether the account exists.</summary>
public sealed record ForgotPasswordDto(bool EmailConfigured);

public sealed record ToolUseDto(JobKind Kind, int Count);

/// <summary>Counts and account details only. Job figures start again when the server restarts.</summary>
public sealed record AdminDashboardDto(
    int Customers,
    int Disabled,
    DateTimeOffset[] RecentSignUps,
    AdminUserDto[] Newest,
    int JobsRun,
    int FailedJobs,
    DateTimeOffset CountingSince,
    ToolUseDto[] Tools,
    ProviderStatusDto[] Providers,
    bool EmailConfigured);
