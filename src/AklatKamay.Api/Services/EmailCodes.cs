using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Caching.Memory;

namespace AklatKamay.Api.Services;

/// <summary>
/// Six-digit codes sent to an account's own address. A code lasts 10 minutes, works once and allows five wrong
/// tries; each address gets at most five an hour. Kept in memory, so a restart means asking for a new one.
/// </summary>
public sealed class EmailCodes : IDisposable
{
    public const string Confirm = "confirm", Reset = "reset";
    private const int Tries = 5, PerHour = 5;

    private sealed class Entry(string code)
    {
        public string Code { get; } = code;
        public int Wrong { get; set; }
    }

    private readonly MemoryCache _codes = new(new MemoryCacheOptions { SizeLimit = 20_000 });
    private readonly MemoryCache _issued = new(new MemoryCacheOptions { SizeLimit = 20_000 });

    /// <summary>Null when this address has had enough for now; its last code still works.</summary>
    public string? Issue(string purpose, string email)
    {
        var key = Key(purpose, email);
        var issued = _issued.GetOrCreate(key, entry =>
        {
            entry.Size = 1;
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1);
            return new int[1];
        })!;
        if (Interlocked.Increment(ref issued[0]) > PerHour) return null;

        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", CultureInfo.InvariantCulture);
        _codes.Set(key, new Entry(code), new MemoryCacheEntryOptions { Size = 1, AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10) });
        return code;
    }

    public bool Check(string purpose, string email, string code)
    {
        if (!_codes.TryGetValue(Key(purpose, email), out Entry? entry)) return false;
        lock (entry!)
        {
            if (entry.Wrong >= Tries) return false;
            if (CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(entry.Code), Encoding.UTF8.GetBytes(code.Replace(" ", "")))) return true;
            entry.Wrong++;
            return false;
        }
    }

    public void Use(string purpose, string email) => _codes.Remove(Key(purpose, email));

    public void Dispose()
    {
        _codes.Dispose();
        _issued.Dispose();
    }

    private static string Key(string purpose, string email) => purpose + ":" + email.Trim().ToUpperInvariant();
}
