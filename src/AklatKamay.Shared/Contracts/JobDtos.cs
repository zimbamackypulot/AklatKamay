namespace AklatKamay.Shared.Contracts;

/// <summary>Live job status sent to the customer group <c>job-{jobId}</c>.</summary>
public sealed record JobProgressDto(
    Guid JobId,
    JobKind Kind,
    JobStatus Status,
    int Step,
    int TotalSteps,
    string Message,
    string? Error = null,
    string? DownloadUrl = null,
    string? FileName = null);

/// <summary>Returned by PDF endpoints. The download URL works once.</summary>
public sealed record DownloadTicketDto(
    Guid JobId,
    string DownloadUrl,
    string FileName,
    long OutputBytes,
    long InputBytes);

public sealed record PdfPageDto(int Number, double Width, double Height, int Rotation);

public sealed record PdfInfoDto(int PageCount, IReadOnlyList<PdfPageDto> Pages);

public sealed record ExtractedTextDto(string Text, int PageCount, bool Truncated);

/// <summary>Metadata only. Never add document content, file names or user text here.</summary>
public sealed record AdminJobDto(
    string ShortId,
    JobKind Kind,
    JobStatus Status,
    ProviderKind? Provider,
    DateTimeOffset StartedAt,
    double? DurationMs);

public sealed record AdminTelemetryDto(
    IReadOnlyList<AdminJobDto> ActiveJobs,
    IReadOnlyList<AdminJobDto> RecentJobs,
    int TotalJobs,
    int FailedJobs,
    int FallbackCount,
    int RateLimitCount,
    double AverageDurationMs,
    double ErrorRate,
    double FallbackRate,
    int FilesCleaned,
    int FilesPending,
    DateTimeOffset? LastCleanupAt,
    DateTimeOffset GeneratedAt);
