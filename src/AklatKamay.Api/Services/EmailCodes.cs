using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace AklatKamay.Api.Services;

/// <summary>
/// Six-digit codes sent to an account's own address. A code lasts 10 minutes, works once and allows five wrong
/// submissions; each address gets at most five an hour.
/// </summary>
public sealed class EmailCodes(StateStore state)
{
    public const string Confirm = "confirm", Reset = "reset";
    private const int Tries = 5, PerHour = 5;

    /// <summary>Null when this address has had enough for now; its last code still works.</summary>
    public async Task<string?> IssueAsync(string purpose, string email)
    {
        var key = Key(purpose, email);
        if (await state.IncrementAsync("issued:" + key, TimeSpan.FromHours(1)) > PerHour) return null;

        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", CultureInfo.InvariantCulture);
        await state.SetAsync("code:" + key, code, TimeSpan.FromMinutes(10));
        await state.RemoveAsync("tries:" + key);
        return code;
    }

    public async Task<bool> CheckAsync(string purpose, string email, string code)
    {
        var key = Key(purpose, email);
        var right = await state.GetAsync("code:" + key);
        // Counted before comparing, so many guesses at once cannot slip past the limit.
        if (right is null || await state.IncrementAsync("tries:" + key, TimeSpan.FromMinutes(10)) > Tries) return false;
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(right), Encoding.UTF8.GetBytes(code.Replace(" ", "")));
    }

    public Task UseAsync(string purpose, string email) => state.RemoveAsync("code:" + Key(purpose, email));

    private static string Key(string purpose, string email) => purpose + ":" + email.Trim().ToUpperInvariant();
}
