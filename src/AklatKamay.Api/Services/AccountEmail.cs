using System.Net;
using System.Net.Mail;
using AklatKamay.Api.Infrastructure;
using Microsoft.Extensions.Options;

namespace AklatKamay.Api.Services;

public interface IAccountEmail
{
    bool IsConfigured { get; }
    Task SendPasswordResetAsync(string to, string code, CancellationToken ct);
    Task SendConfirmationAsync(string to, string code, CancellationToken ct);
}

public sealed class SmtpAccountEmail(IOptions<EmailOptions> options, IHostEnvironment environment, ILogger<SmtpAccountEmail> logger) : IAccountEmail
{
    private readonly EmailOptions _options = options.Value;

    private bool HasServer => !string.IsNullOrWhiteSpace(_options.Host) && !string.IsNullOrWhiteSpace(_options.From);

    /// <summary>Codes go to a local file instead of an inbox. Never outside a developer's machine.</summary>
    private bool TestMode => !HasServer && _options.TestMode && environment.IsDevelopment();

    public bool IsConfigured => HasServer || TestMode;

    public Task SendPasswordResetAsync(string to, string code, CancellationToken ct) => SendAsync(to, code,
        $"{code} is your AklatKamay password code",
        $"Your code to choose a new password is:\n\n{code}\n\nIt works for 10 minutes. If you did not ask for this, ignore this email.", ct);

    public Task SendConfirmationAsync(string to, string code, CancellationToken ct) => SendAsync(to, code,
        $"{code} is your AklatKamay sign-up code",
        $"Your code to finish creating your account is:\n\n{code}\n\nIt works for 10 minutes. If you did not sign up, ignore this email.", ct);

    private async Task SendAsync(string to, string code, string subject, string body, CancellationToken ct)
    {
        if (TestMode)
        {
            var folder = Path.Combine(environment.ContentRootPath, "App_Data");
            Directory.CreateDirectory(folder);
            await File.AppendAllTextAsync(Path.Combine(folder, "codes.txt"), $"{DateTime.Now:HH:mm:ss}  {to}  code: {code}{Environment.NewLine}", ct);
            return;
        }

        if (!HasServer)
        {
            // A code is as good as a password, so it is only ever printed on a developer's machine.
            if (environment.IsDevelopment()) logger.LogWarning("Email is not set up. Code for {To}: {Code}", to, code);
            else logger.LogWarning("Email is not set up, so a code could not be sent.");
            return;
        }

        using var message = new MailMessage(_options.From, to) { Subject = subject, Body = body };
        using var smtp = new SmtpClient(_options.Host, _options.Port)
        {
            EnableSsl = true,
            Credentials = new NetworkCredential(_options.User, _options.Password)
        };

        try
        {
            await smtp.SendMailAsync(message, ct);
        }
        catch (SmtpException ex)
        {
            logger.LogError(ex, "Could not send an account email.");
        }
    }
}
