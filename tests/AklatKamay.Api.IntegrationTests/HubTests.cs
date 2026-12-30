using System.Net;
using System.Text.Json;
using System.Threading.Channels;
using AklatKamay.Shared.Common;
using AklatKamay.Shared.Contracts;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;

namespace AklatKamay.Api.IntegrationTests;

public sealed class HubTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static async Task<List<JobProgressDto>> ReadUntilFinished(ChannelReader<JobProgressDto> reader)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var updates = new List<JobProgressDto>();
        do updates.Add(await reader.ReadAsync(timeout.Token));
        while (updates[^1].Status is not (JobStatus.Completed or JobStatus.Failed));
        return updates;
    }

    private static Channel<T> Listen<T>(HubConnection hub, string method)
    {
        var channel = Channel.CreateUnbounded<T>();
        hub.On<T>(method, value => channel.Writer.TryWrite(value));
        return channel;
    }

    [Fact]
    public async Task Job_group_gets_live_status_and_the_download_link_and_others_do_not()
    {
        var cookie = await factory.Cookie();
        await using var mine = factory.Hub(cookie);
        await using var other = factory.Hub(await factory.Cookie());
        var updates = Listen<JobProgressDto>(mine, HubMethods.JobProgress);
        var leaked = Listen<JobProgressDto>(other, HubMethods.JobProgress);
        await mine.StartAsync();
        await other.StartAsync();
        var jobId = Guid.NewGuid();
        await mine.InvokeAsync<JobProgressDto?>(HubMethods.JoinJob, jobId);
        await other.InvokeAsync<JobProgressDto?>(HubMethods.JoinJob, Guid.NewGuid());

        await factory.SignedInClient().PostFiles(ApiRoutes.PdfCompress, [TestFiles.Pdf(1)], jobId);
        var seen = await ReadUntilFinished(updates.Reader);

        Assert.Equal(JobStatus.Queued, seen[0].Status);
        Assert.Contains(seen, u => u.Status == JobStatus.Processing);
        Assert.Equal(JobStatus.Completed, seen[^1].Status);
        Assert.StartsWith(ApiRoutes.Files, seen[^1].DownloadUrl);
        Assert.False(leaked.Reader.TryRead(out _));
    }

    [Fact]
    public async Task Failed_jobs_report_the_error()
    {
        await using var hub = factory.Hub(await factory.Cookie());
        var updates = Listen<JobProgressDto>(hub, HubMethods.JobProgress);
        await hub.StartAsync();
        var jobId = Guid.NewGuid();
        await hub.InvokeAsync<JobProgressDto?>(HubMethods.JoinJob, jobId);

        await factory.SignedInClient().PostFiles(ApiRoutes.PdfCompress, ["junk"u8.ToArray()], jobId);
        var seen = await ReadUntilFinished(updates.Reader);

        Assert.Equal(JobStatus.Failed, seen[^1].Status);
        Assert.NotNull(seen[^1].Error);
    }

    [Fact]
    public async Task The_hub_is_closed_to_visitors()
    {
        await using var hub = factory.Hub();

        await Assert.ThrowsAsync<HttpRequestException>(() => hub.StartAsync());
    }

    [Fact]
    public async Task Customers_cannot_join_the_admin_group()
    {
        await using var hub = factory.Hub(await factory.Cookie());
        await hub.StartAsync();

        await Assert.ThrowsAsync<HubException>(() => hub.InvokeAsync<AdminTelemetryDto>(HubMethods.JoinAdmins));
    }

    [Fact]
    public async Task Admins_see_metadata_but_never_text_keys_or_download_links()
    {
        await using var admin = factory.Hub(await factory.Cookie(admin: true));
        var telemetry = Listen<AdminTelemetryDto>(admin, HubMethods.AdminTelemetry);
        await admin.StartAsync();
        await admin.InvokeAsync<AdminTelemetryDto>(HubMethods.JoinAdmins);
        var client = factory.SignedInClient();

        await client.PostFiles(ApiRoutes.PdfCompress, [TestFiles.Pdf(1)]);
        var request = new HttpRequestMessage(HttpMethod.Post, ApiRoutes.Paraphrase)
        {
            Content = System.Net.Http.Json.JsonContent.Create(
                new ParaphraseRequest { Text = "PRIVATE-SENTENCE" }, options: AppJson.Options)
        };
        var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        AdminTelemetryDto latest;
        do latest = await telemetry.Reader.ReadAsync(timeout.Token);
        while (!latest.RecentJobs.Any(j => j.Kind == JobKind.Paraphrase));

        Assert.Empty(latest.ActiveJobs);
        Assert.True(latest.FailedJobs >= 1);
        var json = JsonSerializer.Serialize(latest, AppJson.Options);
        Assert.DoesNotContain("PRIVATE-SENTENCE", json);
        Assert.DoesNotContain(ApiRoutes.Files, json);
    }
}
