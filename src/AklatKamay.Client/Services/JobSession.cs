using AklatKamay.Shared.Contracts;

namespace AklatKamay.Client.Services;

/// <summary>Follows one job at a time: live progress from SignalR, with the HTTP response as the fallback.</summary>
public sealed class JobSession : IAsyncDisposable
{
    private readonly IJobHubClient _hub;
    private readonly Func<JobProgressDto, Task> _onChanged;
    private Guid _jobId;

    public JobSession(IJobHubClient hub, Func<JobProgressDto, Task> onChanged)
    {
        _hub = hub;
        _onChanged = onChanged;
        hub.ProgressChanged += OnProgress;
    }

    public JobProgressDto? Progress { get; private set; }
    public bool LiveUpdates { get; private set; } = true;

    public async Task<Guid> StartAsync(JobKind kind)
    {
        if (_jobId != Guid.Empty) await _hub.LeaveAsync(_jobId);
        _jobId = Guid.NewGuid();
        Progress = new JobProgressDto(_jobId, kind, JobStatus.Queued, 0, 4, "Queued");
        LiveUpdates = await _hub.JoinAsync(_jobId);
        return _jobId;
    }

    public void Finish(string? error)
    {
        if (Progress is null) return;
        var status = error is null ? JobStatus.Completed : JobStatus.Failed;
        Progress = Progress with
        {
            Status = status,
            Step = Progress.TotalSteps,
            Message = status.ToString(),
            Error = error
        };
    }

    public void Clear() => Progress = null;

    private void OnProgress(JobProgressDto update)
    {
        if (update.JobId != _jobId) return;

        // A late "Processing" message must not undo a finished state.
        var finished = Progress?.Status is JobStatus.Completed or JobStatus.Failed;
        if (finished && update.Status is JobStatus.Queued or JobStatus.Processing) return;

        Progress = update;
        _ = _onChanged(update);
    }

    public async ValueTask DisposeAsync()
    {
        _hub.ProgressChanged -= OnProgress;
        if (_jobId != Guid.Empty) await _hub.LeaveAsync(_jobId);
    }
}
