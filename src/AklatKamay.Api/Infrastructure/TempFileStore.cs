using System.Buffers.Text;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;

namespace AklatKamay.Api.Infrastructure;

public sealed class TempFile
{
    public required string Token { get; init; }
    public required string Path { get; init; }
    public required string DownloadName { get; init; }
    public required string ContentType { get; init; }
    public required DateTimeOffset ExpiresAt { get; init; }
    internal int Claimed;
}

/// <summary>The only place generated documents touch disk. Files are single-download and short-lived.</summary>
public sealed class TempFileStore
{
    private const string Extension = ".aktmp";
    private readonly ConcurrentDictionary<string, TempFile> _files = new();
    private readonly TimeProvider _time;
    private readonly TimeSpan _ttl;
    private readonly ILogger<TempFileStore> _logger;
    private int _cleaned;

    public TempFileStore(IOptions<JobOptions> options, TimeProvider time, ILogger<TempFileStore> logger)
    {
        _time = time;
        _logger = logger;
        _ttl = TimeSpan.FromMinutes(options.Value.FileTtlMinutes);
        Directory = string.IsNullOrWhiteSpace(options.Value.TempDirectory)
            ? System.IO.Path.Combine(System.IO.Path.GetTempPath(), "aklatkamay")
            : options.Value.TempDirectory;
        System.IO.Directory.CreateDirectory(Directory);
    }

    public string Directory { get; }
    public int CleanedCount => _cleaned;
    public int PendingCount => _files.Count;
    public DateTimeOffset? LastCleanupAt { get; private set; }

    /// <summary>Raised after a file is removed, so admins get cleanup confirmation.</summary>
    public event Action? Cleaned;

    public async Task<TempFile> SaveAsync(byte[] content, string downloadName, string contentType, CancellationToken ct)
    {
        var path = System.IO.Path.Combine(Directory, Guid.NewGuid().ToString("N") + Extension);
        await File.WriteAllBytesAsync(path, content, ct);
        var file = new TempFile
        {
            Token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32)),
            Path = path,
            DownloadName = downloadName,
            ContentType = contentType,
            ExpiresAt = _time.GetUtcNow() + _ttl
        };
        _files[file.Token] = file;
        return file;
    }

    /// <summary>Reserves a file for one download.</summary>
    public TempFile? TryClaim(string token) =>
        _files.TryGetValue(token, out var file)
        && file.ExpiresAt > _time.GetUtcNow()
        && File.Exists(file.Path)
        && Interlocked.CompareExchange(ref file.Claimed, 1, 0) == 0
            ? file
            : null;

    /// <summary>Makes a file downloadable again after an interrupted transfer.</summary>
    public void Release(TempFile file) => Interlocked.Exchange(ref file.Claimed, 0);

    public void Delete(TempFile file)
    {
        try
        {
            File.Delete(file.Path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning("Temp file delete failed ({Error}); the sweeper will retry.", ex.GetType().Name);
            return;
        }

        if (_files.TryRemove(file.Token, out _))
        {
            Interlocked.Increment(ref _cleaned);
            LastCleanupAt = _time.GetUtcNow();
            Cleaned?.Invoke();
        }
    }

    public void SweepExpired()
    {
        var now = _time.GetUtcNow();
        foreach (var file in _files.Values.Where(f => f.ExpiresAt <= now))
        {
            Delete(file);
        }
    }

    /// <summary>Removes leftovers from an earlier run and everything still pending.</summary>
    public void PurgeAll()
    {
        foreach (var file in _files.Values)
        {
            Delete(file);
        }

        foreach (var path in System.IO.Directory.EnumerateFiles(Directory, "*" + Extension))
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning("Leftover temp file could not be removed ({Error}).", ex.GetType().Name);
            }
        }
    }
}
