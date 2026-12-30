using AklatKamay.Api.Services;
using AklatKamay.Shared.Common;
using AklatKamay.Shared.Contracts;

namespace AklatKamay.Api.Endpoints;

public static class TextEndpoints
{
    public static void MapTextEndpoints(this IEndpointRouteBuilder app, string rateLimitPolicy, string feedbackPolicy)
    {
        var group = app.MapGroup("").RequireAuthorization().RequireRateLimiting(rateLimitPolicy);

        group.MapPost(ApiRoutes.Paraphrase, (ParaphraseRequest body, HttpRequest request, ITextToolService text, JobTracker tracker) =>
            RunAsync(request, JobKind.Paraphrase, tracker, (context, ct) => text.ParaphraseAsync(body, context, ct), r => r.Provider));

        group.MapPost(ApiRoutes.Summarize, (SummarizeRequest body, HttpRequest request, ITextToolService text, JobTracker tracker) =>
            RunAsync(request, JobKind.Summarize, tracker, (context, ct) => text.SummarizeAsync(body, context, ct), r => r.Provider));

        group.MapPost(ApiRoutes.Grammar, (GrammarRequest body, HttpRequest request, ITextToolService text, JobTracker tracker) =>
            RunAsync(request, JobKind.Grammar, tracker, (context, ct) => text.CheckGrammarAsync(body, context, ct), r => r.Provider));

        group.MapPost(ApiRoutes.Translate, (TranslateRequest body, HttpRequest request, ITextToolService text, JobTracker tracker) =>
            RunAsync(request, JobKind.Translate, tracker, (context, ct) => text.TranslateAsync(body, context, ct), r => r.Provider));

        group.MapPost(ApiRoutes.Humanize, (HumanizeRequest body, HttpRequest request, ITextToolService text, JobTracker tracker) =>
            RunAsync(request, JobKind.Humanize, tracker, (context, ct) => text.HumanizeAsync(body, context, ct), r => r.Provider));

        group.MapPost(ApiRoutes.Detect, (DetectRequest body, HttpRequest request, ITextToolService text, JobTracker tracker) =>
            RunAsync(request, JobKind.Detect, tracker, (context, ct) => text.DetectAsync(body, context, ct), r => r.Provider));

        group.MapPost(ApiRoutes.Create, (CreateRequest body, HttpRequest request, ITextToolService text, JobTracker tracker) =>
            RunAsync(request, JobKind.Create, tracker, (context, ct) => text.CreateAsync(body, context, ct), r => r.Provider));

        app.MapGet(ApiRoutes.Providers, (HttpRequest request, ITextToolService text) =>
            ApiResults.Ok(text.GetProviders(Context(request))))
            .RequireAuthorization();

        app.MapPost(ApiRoutes.Feedback, async (ContactFormDto form, IWeb3FormsService mail, CancellationToken ct) =>
                ApiResults.From(await mail.SendFeedbackAsync(form, ct)))
            .RequireRateLimiting(feedbackPolicy);
    }

    private static ProviderContext Context(HttpRequest request) => new(request.Headers[ApiHeaders.GeminiKey].FirstOrDefault());

    private static async Task<IResult> RunAsync<T>(
        HttpRequest request,
        JobKind kind,
        JobTracker tracker,
        Func<ProviderContext, CancellationToken, Task<Result<T>>> work,
        Func<T, ProviderKind> providerOf)
    {
        var ct = request.HttpContext.RequestAborted;
        await using var job = await tracker.StartAsync(request.JobId(), kind, 2, ct);
        if (job is null) return ApiResults.Fail<T>("That job is already running.");

        var result = await work(Context(request), ct);
        if (result.IsSuccess)
        {
            job.Provider = providerOf(result.Value!);
            await job.CompleteAsync();
        }
        else
        {
            await job.FailAsync(result.Error!);
        }

        return ApiResults.From(result);
    }
}
