namespace AklatKamay.Api.Infrastructure;

/// <summary>Deletes a downloaded temp file as soon as its response has been sent.</summary>
public sealed class TempFileCleanupMiddleware(RequestDelegate next, TempFileStore store)
{
    public const string ItemKey = "AklatKamay.TempFile";

    public async Task InvokeAsync(HttpContext context)
    {
        var sent = false;
        try
        {
            await next(context);
            sent = !context.RequestAborted.IsCancellationRequested
                && context.Response.StatusCode == StatusCodes.Status200OK;
        }
        finally
        {
            if (context.Items[ItemKey] is TempFile file)
            {
                if (sent) store.Delete(file);
                else store.Release(file);
            }
        }
    }
}

/// <summary>Removes files that were never downloaded.</summary>
public sealed class TempFileSweeper(TempFileStore store, TimeProvider time) : BackgroundService
{
    public override Task StartAsync(CancellationToken cancellationToken)
    {
        store.PurgeAll();
        return base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30), time);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            store.SweepExpired();
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        store.PurgeAll();
    }
}
