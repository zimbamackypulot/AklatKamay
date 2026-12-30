using AklatKamay.Api.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AklatKamay.Api.IntegrationTests;

public sealed class CleanupMiddlewareTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "aklatkamay-tests", Guid.NewGuid().ToString("N"));
    private readonly TempFileStore _store;

    public CleanupMiddlewareTests() => _store = new TempFileStore(
        Options.Create(new JobOptions { TempDirectory = _directory }), TimeProvider.System, NullLogger<TempFileStore>.Instance);

    private async Task<TempFile> RunAsync(RequestDelegate next, CancellationToken aborted = default)
    {
        var file = await _store.SaveAsync([1], "a.pdf", "application/pdf", default);
        var context = new DefaultHttpContext { RequestAborted = aborted };
        context.Items[TempFileCleanupMiddleware.ItemKey] = _store.TryClaim(file.Token);
        await new TempFileCleanupMiddleware(next, _store).InvokeAsync(context);
        return file;
    }

    [Fact]
    public async Task Deletes_after_a_successful_response()
    {
        var file = await RunAsync(_ => Task.CompletedTask);

        Assert.False(File.Exists(file.Path));
    }

    [Fact]
    public async Task Keeps_the_file_for_retry_when_the_client_disconnects()
    {
        var file = await RunAsync(_ => Task.CompletedTask, new CancellationToken(canceled: true));

        Assert.True(File.Exists(file.Path));
        Assert.NotNull(_store.TryClaim(file.Token));
    }

    [Fact]
    public async Task Keeps_the_file_for_retry_when_sending_throws()
    {
        var file = await _store.SaveAsync([1], "a.pdf", "application/pdf", default);
        var context = new DefaultHttpContext();
        context.Items[TempFileCleanupMiddleware.ItemKey] = _store.TryClaim(file.Token);
        var middleware = new TempFileCleanupMiddleware(_ => throw new IOException(), _store);

        await Assert.ThrowsAsync<IOException>(() => middleware.InvokeAsync(context));

        Assert.NotNull(_store.TryClaim(file.Token));
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);
}
