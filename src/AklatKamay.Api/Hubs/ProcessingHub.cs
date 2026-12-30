using AklatKamay.Api.Infrastructure;
using AklatKamay.Api.Services;
using AklatKamay.Shared.Common;
using AklatKamay.Shared.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace AklatKamay.Api.Hubs;

[Authorize]
public sealed class ProcessingHub(JobTracker tracker) : Hub
{
    /// <summary>The job id is a client-generated GUID, so knowing it is what grants access.</summary>
    public async Task<JobProgressDto?> JoinJob(Guid jobId)
    {
        if (jobId == Guid.Empty) throw new HubException("Invalid job id.");
        await Groups.AddToGroupAsync(Context.ConnectionId, HubGroups.Job(jobId));
        return tracker.LastProgress(jobId);
    }

    public Task LeaveJob(Guid jobId) => Groups.RemoveFromGroupAsync(Context.ConnectionId, HubGroups.Job(jobId));

    [Authorize(Policy = AccountSetup.AdminPolicy)]
    public async Task<AdminTelemetryDto> JoinAdmins()
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, HubGroups.Admins);
        return tracker.Snapshot();
    }
}
