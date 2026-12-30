using System.Diagnostics;
using AklatKamay.Api.Hubs;
using AklatKamay.Api.Infrastructure;
using AklatKamay.Shared.Common;
using AklatKamay.Shared.Contracts;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;

namespace AklatKamay.Api.Services;

/// <summary>Tracks jobs in memory, pushes progress to customers and metadata-only telemetry to admins.</summary>
public sealed class JobTracker
{
    private const int RecentLimit = 50;
    private const int ProgressLimit = 200;

    private readonly IHubContext<ProcessingHub> _hub;
    private readonly TempFileStore _files;
    private readonly TimeProvider _time;
    private readonly SemaphoreSlim _slots;
    private readonly Lock _gate = new();
    private readonly Dictionary<Guid, AdminJobDto> _active = [];
    private readonly LinkedList<AdminJobDto> _recent = new();
    private readonly Dictionary<Guid, JobProgressDto> _progress = [];
    private readonly Queue<Guid> _progressOrder = new();
    private int _total, _failed, _finished, _fallbacks, _rateLimits;
    private double _totalDurationMs;
    private readonly Dictionary<JobKind, int> _byKind = [];
    private readonly DateTimeOffset _since;

    public JobTracker(IHubContext<ProcessingHub> hub, TempFileStore files, IOptions<JobOptions> options, TimeProvider time)
    {
        _hub = hub;
        _files = files;
        _time = time;
        _since = time.GetUtcNow();
        _slots = new SemaphoreSlim(Math.Max(1, options.Value.MaxConcurrentJobs));
        files.Cleaned += () => _ = PublishTelemetryAsync();
    }

    /// <summary>Registers a job and waits for a free slot. Returns null if the job id is already running.</summary>
    public async Task<JobScope?> StartAsync(Guid jobId, JobKind kind, int totalSteps, CancellationToken ct)
    {
        lock (_gate)
        {
            if (!_active.TryAdd(jobId, new AdminJobDto(jobId.ToString("N")[..8], kind, JobStatus.Queued, null, _time.GetUtcNow(), null)))
            {
                return null;
            }

            _total++;
            _byKind[kind] = _byKind.GetValueOrDefault(kind) + 1;
        }

        var scope = new JobScope(this, jobId, kind, totalSteps);
        try
        {
            await scope.PublishAsync(JobStatus.Queued, 0, "Queued");
            await _slots.WaitAsync(ct);
            scope.HoldsSlot = true;
            await scope.StepAsync(1, "Processing");
            return scope;
        }
        catch
        {
            await scope.DisposeAsync();
            throw;
        }
    }

    public JobProgressDto? LastProgress(Guid jobId)
    {
        lock (_gate) return _progress.GetValueOrDefault(jobId);
    }

    public Task RecordFallbackAsync()
    {
        lock (_gate) _fallbacks++;
        return PublishTelemetryAsync();
    }

    public Task RecordRateLimitAsync()
    {
        lock (_gate) _rateLimits++;
        return PublishTelemetryAsync();
    }

    /// <summary>Totals since the server started, most used tool first.</summary>
    public (int Total, int Failed, DateTimeOffset Since, ToolUseDto[] Tools) Usage()
    {
        lock (_gate)
        {
            return (_total, _failed, _since,
                [.. _byKind.OrderByDescending(k => k.Value).ThenBy(k => k.Key).Select(k => new ToolUseDto(k.Key, k.Value))]);
        }
    }

    public AdminTelemetryDto Snapshot()
    {
        lock (_gate)
        {
            return new AdminTelemetryDto(
                [.. _active.Values.OrderBy(j => j.StartedAt)],
                [.. _recent],
                _total,
                _failed,
                _fallbacks,
                _rateLimits,
                _finished == 0 ? 0 : _totalDurationMs / _finished,
                _finished == 0 ? 0 : (double)_failed / _finished,
                _total == 0 ? 0 : Math.Min(1, (double)_fallbacks / _total),
                _files.CleanedCount,
                _files.PendingCount,
                _files.LastCleanupAt,
                _time.GetUtcNow());
        }
    }

    public Task PublishTelemetryAsync() =>
        _hub.Clients.Group(HubGroups.Admins).SendAsync(HubMethods.AdminTelemetry, Snapshot());

    private Task SendProgressAsync(JobProgressDto progress)
    {
        lock (_gate)
        {
            if (!_progress.ContainsKey(progress.JobId)) _progressOrder.Enqueue(progress.JobId);
            _progress[progress.JobId] = progress;
            while (_progressOrder.Count > ProgressLimit) _progress.Remove(_progressOrder.Dequeue());

            if (_active.TryGetValue(progress.JobId, out var job) && progress.Status is JobStatus.Queued or JobStatus.Processing)
            {
                _active[progress.JobId] = job with { Status = progress.Status };
            }
        }

        return _hub.Clients.Group(HubGroups.Job(progress.JobId)).SendAsync(HubMethods.JobProgress, progress);
    }

    private void Finish(Guid jobId, JobStatus status, ProviderKind? provider, double durationMs)
    {
        lock (_gate)
        {
            if (!_active.Remove(jobId, out var job)) return;
            _finished++;
            _totalDurationMs += durationMs;
            if (status == JobStatus.Failed) _failed++;
            _recent.AddFirst(job with { Status = status, Provider = provider, DurationMs = durationMs });
            while (_recent.Count > RecentLimit) _recent.RemoveLast();
        }
    }

    public sealed class JobScope(JobTracker tracker, Guid jobId, JobKind kind, int totalSteps) : IAsyncDisposable
    {
        private readonly Stopwatch _watch = Stopwatch.StartNew();
        private bool _done;

        public Guid JobId => jobId;
        public ProviderKind? Provider { get; set; }
        internal bool HoldsSlot { get; set; }

        public Task StepAsync(int step, string message) => PublishAsync(JobStatus.Processing, step, message);

        public Task CompleteAsync(string? downloadUrl = null, string? fileName = null) =>
            EndAsync(JobStatus.Completed, "Completed", null, downloadUrl, fileName);

        public Task FailAsync(string error) => EndAsync(JobStatus.Failed, "Failed", error, null, null);

        internal async Task PublishAsync(JobStatus status, int step, string message)
        {
            await tracker.SendProgressAsync(new JobProgressDto(jobId, kind, status, step, totalSteps, message));
            await tracker.PublishTelemetryAsync();
        }

        private async Task EndAsync(JobStatus status, string message, string? error, string? url, string? fileName)
        {
            if (_done) return;
            _done = true;
            tracker.Finish(jobId, status, Provider, _watch.Elapsed.TotalMilliseconds);
            await tracker.SendProgressAsync(new JobProgressDto(jobId, kind, status, totalSteps, totalSteps, message, error, url, fileName));
            await tracker.PublishTelemetryAsync();
        }

        public async ValueTask DisposeAsync()
        {
            await FailAsync("The job did not finish.");
            if (HoldsSlot)
            {
                HoldsSlot = false;
                tracker._slots.Release();
            }
        }
    }
}
