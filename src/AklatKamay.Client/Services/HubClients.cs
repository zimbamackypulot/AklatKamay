using AklatKamay.Shared.Common;
using AklatKamay.Shared.Contracts;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;

namespace AklatKamay.Client.Services;

public interface IJobHubClient : IAsyncDisposable
{
    event Action<JobProgressDto>? ProgressChanged;

    /// <summary>Returns false when live updates are unavailable. Jobs still work without them.</summary>
    Task<bool> JoinAsync(Guid jobId);
    Task LeaveAsync(Guid jobId);
}

public interface IAdminHubClient : IAsyncDisposable
{
    event Action<AdminTelemetryDto>? TelemetryReceived;
    event Action<bool>? ConnectionChanged;
    Task<Result<AdminTelemetryDto>> ConnectAsync();
    Task DisconnectAsync();
}

internal static class HubFactory
{
    // The sign-in cookie travels with the connection, so no token is passed around.
    public static HubConnection Create(ClientSettings settings) => new HubConnectionBuilder()
        .WithUrl(new Uri(settings.ApiBase, ApiRoutes.Hub.TrimStart('/')))
        .AddJsonProtocol(o => o.PayloadSerializerOptions = new(AppJson.Options))
        .WithAutomaticReconnect()
        .Build();

    public static bool IsHubError(Exception ex) =>
        ex is HttpRequestException or HubException or InvalidOperationException or IOException or TaskCanceledException
            or System.Net.WebSockets.WebSocketException;
}

public sealed class JobHubClient(ClientSettings settings) : IJobHubClient
{
    private readonly HashSet<Guid> _joined = [];
    private readonly SemaphoreSlim _start = new(1);
    private HubConnection? _connection;

    public event Action<JobProgressDto>? ProgressChanged;

    public async Task<bool> JoinAsync(Guid jobId)
    {
        try
        {
            var connection = await ConnectedAsync();
            _joined.Add(jobId);
            await JoinCoreAsync(connection, jobId);
            return true;
        }
        catch (Exception ex) when (HubFactory.IsHubError(ex))
        {
            return false;
        }
    }

    public async Task LeaveAsync(Guid jobId)
    {
        if (!_joined.Remove(jobId) || _connection?.State != HubConnectionState.Connected) return;
        try
        {
            await _connection.InvokeAsync(HubMethods.LeaveJob, jobId);
        }
        catch (Exception ex) when (HubFactory.IsHubError(ex))
        {
            // The server drops group membership when the connection closes.
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null) await _connection.DisposeAsync();
    }

    private async Task<HubConnection> ConnectedAsync()
    {
        await _start.WaitAsync();
        try
        {
            if (_connection is null)
            {
                _connection = HubFactory.Create(settings);
                _connection.On<JobProgressDto>(HubMethods.JobProgress, p => ProgressChanged?.Invoke(p));
                _connection.Reconnected += async _ =>
                {
                    // Group membership is lost on reconnect.
                    foreach (var id in _joined.ToArray()) await JoinCoreAsync(_connection, id);
                };
            }

            if (_connection.State == HubConnectionState.Disconnected) await _connection.StartAsync();
            return _connection;
        }
        finally
        {
            _start.Release();
        }
    }

    private async Task JoinCoreAsync(HubConnection connection, Guid jobId)
    {
        var latest = await connection.InvokeAsync<JobProgressDto?>(HubMethods.JoinJob, jobId);
        if (latest is not null) ProgressChanged?.Invoke(latest);
    }
}

public sealed class AdminHubClient(ClientSettings settings) : IAdminHubClient
{
    private HubConnection? _connection;

    public event Action<AdminTelemetryDto>? TelemetryReceived;
    public event Action<bool>? ConnectionChanged;

    public async Task<Result<AdminTelemetryDto>> ConnectAsync()
    {
        await DisconnectAsync();
        var connection = HubFactory.Create(settings);
        connection.On<AdminTelemetryDto>(HubMethods.AdminTelemetry, t => TelemetryReceived?.Invoke(t));
        connection.Reconnecting += _ => Notify(false);
        connection.Closed += _ => Notify(false);
        connection.Reconnected += async _ =>
        {
            TelemetryReceived?.Invoke(await connection.InvokeAsync<AdminTelemetryDto>(HubMethods.JoinAdmins));
            await Notify(true);
        };

        try
        {
            await connection.StartAsync();
            var snapshot = await connection.InvokeAsync<AdminTelemetryDto>(HubMethods.JoinAdmins);
            _connection = connection;
            return Result<AdminTelemetryDto>.Ok(snapshot);
        }
        catch (Exception ex) when (HubFactory.IsHubError(ex))
        {
            await connection.DisposeAsync();
            return Result<AdminTelemetryDto>.Fail("The live monitor is unavailable. Log in again, or check the server.");
        }
    }

    public async Task DisconnectAsync()
    {
        if (_connection is null) return;
        var connection = _connection;
        _connection = null;
        await connection.DisposeAsync();
    }

    public async ValueTask DisposeAsync() => await DisconnectAsync();

    private Task Notify(bool connected)
    {
        ConnectionChanged?.Invoke(connected);
        return Task.CompletedTask;
    }
}
