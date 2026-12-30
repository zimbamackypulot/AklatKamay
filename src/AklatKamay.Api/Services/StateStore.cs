using AklatKamay.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace AklatKamay.Api.Services;

/// <summary>
/// Short-lived values every copy of the server must agree on: picture answers, email codes and limits.
/// Kept in the database because a hosted app can run several copies and restart them at any time.
/// </summary>
public sealed class StateStore(IServiceScopeFactory scopes, TimeProvider time)
{
    public const string Schema =
        "CREATE TABLE IF NOT EXISTS appstate (k TEXT NOT NULL PRIMARY KEY, v TEXT NOT NULL, n INTEGER NOT NULL, expires BIGINT NOT NULL)";

    private long Now => time.GetUtcNow().ToUnixTimeSeconds();

    public async Task SetAsync(string key, string value, TimeSpan lifetime)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>().Database;
        // Now and then, throw out what has expired.
        if (Random.Shared.Next(100) == 0) await db.ExecuteSqlRawAsync("DELETE FROM appstate WHERE expires < {0}", Now);
        await db.ExecuteSqlRawAsync(
            "INSERT INTO appstate (k, v, n, expires) VALUES ({0}, {1}, 0, {2}) " +
            "ON CONFLICT (k) DO UPDATE SET v = excluded.v, n = 0, expires = excluded.expires",
            key, value, Now + (long)lifetime.TotalSeconds);
    }

    public Task<string?> GetAsync(string key) => ReadAsync("SELECT v AS \"Value\" FROM appstate WHERE k = {0} AND expires >= {1}", key);

    /// <summary>Reads and removes in one step, so only one caller can get the value.</summary>
    public Task<string?> TakeAsync(string key) => ReadAsync("DELETE FROM appstate WHERE k = {0} AND expires >= {1} RETURNING v AS \"Value\"", key);

    public async Task RemoveAsync(string key)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AppDb>().Database.ExecuteSqlRawAsync("DELETE FROM appstate WHERE k = {0}", key);
    }

    /// <summary>Adds one and returns the count. It starts again once the window has passed.</summary>
    public async Task<int> IncrementAsync(string key, TimeSpan window)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>().Database;
        var rows = await db.SqlQueryRaw<int>(
            "INSERT INTO appstate (k, v, n, expires) VALUES ({0}, '', 1, {1}) ON CONFLICT (k) DO UPDATE SET " +
            "n = CASE WHEN appstate.expires < {2} THEN 1 ELSE appstate.n + 1 END, " +
            "expires = CASE WHEN appstate.expires < {2} THEN excluded.expires ELSE appstate.expires END " +
            "RETURNING n AS \"Value\"",
            key, Now + (long)window.TotalSeconds, Now).ToListAsync();
        return rows[0];
    }

    private async Task<string?> ReadAsync(string sql, string key)
    {
        await using var scope = scopes.CreateAsyncScope();
        var rows = await scope.ServiceProvider.GetRequiredService<AppDb>().Database.SqlQueryRaw<string>(sql, key, Now).ToListAsync();
        return rows.FirstOrDefault();
    }
}
