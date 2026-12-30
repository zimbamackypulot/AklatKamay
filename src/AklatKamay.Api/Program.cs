using System.Security.Claims;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using AklatKamay.Api.Endpoints;
using AklatKamay.Api.Hubs;
using AklatKamay.Api.Infrastructure;
using AklatKamay.Api.Services;
using AklatKamay.Shared.Common;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Options;

const string ApiLimit = "api";
const string FeedbackLimit = "feedback";
const string AuthLimit = "auth";

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

builder.Services.Configure<JobOptions>(config.GetSection("Jobs"));
builder.Services.Configure<ProviderOptions>(config.GetSection("Providers"));
builder.Services.Configure<Web3FormsOptions>(config.GetSection("Web3Forms"));

// Short environment variable names are accepted alongside Section__Key.
builder.Services.PostConfigure<ProviderOptions>(o =>
{
    if (string.IsNullOrWhiteSpace(o.Gemini.ApiKey)) o.Gemini.ApiKey = config["GEMINI_API_KEY"] ?? "";
});
builder.Services.PostConfigure<Web3FormsOptions>(o =>
{
    if (string.IsNullOrWhiteSpace(o.AccessKey)) o.AccessKey = config["WEB3FORMS_ACCESS_KEY"] ?? "";
});

// Uploads stay in memory instead of being buffered to disk by the framework.
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = Limits.MaxUploadBytes + 1024 * 1024);
builder.Services.Configure<FormOptions>(o =>
{
    o.MultipartBodyLengthLimit = Limits.MaxUploadBytes + 1024 * 1024;
    o.MemoryBufferThreshold = (int)Limits.MaxUploadBytes + 1024 * 1024;
});

builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddSignalR().AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<TempFileStore>();
builder.Services.AddHostedService<TempFileSweeper>();
builder.Services.AddSingleton<JobTracker>();
builder.Services.AddSingleton<IPdfService, PdfService>();
builder.Services.AddSingleton<AdminAlerts>();
builder.Services.AddSingleton<IProviderEvents>(sp => sp.GetRequiredService<AdminAlerts>());

builder.Services.AddHttpClient<GeminiClient>((sp, http) =>
{
    http.BaseAddress = new Uri(sp.GetRequiredService<IOptions<ProviderOptions>>().Value.Gemini.BaseUrl);
    http.Timeout = TimeSpan.FromSeconds(60);
});
builder.Services.AddHttpClient<OllamaProvider>((sp, http) =>
{
    http.BaseAddress = new Uri(sp.GetRequiredService<IOptions<ProviderOptions>>().Value.Ollama.BaseUrl);
    http.Timeout = TimeSpan.FromSeconds(120);
});
builder.Services.AddTransient<ITextProvider, GeminiProvider>();
builder.Services.AddTransient<ITextProvider>(sp => sp.GetRequiredService<OllamaProvider>());
builder.Services.AddTransient<ITextProvider, ByokProvider>();
builder.Services.AddScoped<ITextToolService, TextToolService>();
builder.Services.AddHttpClient<IWeb3FormsService, Web3FormsService>(http => http.Timeout = TimeSpan.FromSeconds(20));

builder.AddAccounts();

builder.Services.AddRateLimiter(o =>
{
    static string Client(HttpContext context) => context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    o.AddPolicy(ApiLimit, context => RateLimitPartition.GetFixedWindowLimiter(Client(context), _ => new FixedWindowRateLimiterOptions
    {
        PermitLimit = context.RequestServices.GetRequiredService<IOptions<JobOptions>>().Value.RequestsPerMinute,
        Window = TimeSpan.FromMinutes(1)
    }));
    o.AddPolicy(FeedbackLimit, context => RateLimitPartition.GetFixedWindowLimiter(Client(context), _ => new FixedWindowRateLimiterOptions
    {
        PermitLimit = 5,
        Window = TimeSpan.FromMinutes(10)
    }));
    o.AddPolicy(AuthLimit, context => RateLimitPartition.GetFixedWindowLimiter(Client(context), _ => new FixedWindowRateLimiterOptions
    {
        PermitLimit = context.RequestServices.GetRequiredService<IOptions<AppOptions>>().Value.AuthRequestsPerMinute,
        Window = TimeSpan.FromMinutes(1)
    }));
    // Checked on top of the per-endpoint limits above.
    o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
    {
        var settings = context.RequestServices.GetRequiredService<IOptions<AppOptions>>().Value;
        var path = context.Request.Path;
        if (path.Equals(ApiRoutes.Register, StringComparison.OrdinalIgnoreCase))
        {
            return RateLimitPartition.GetFixedWindowLimiter("signup:" + Client(context), _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = settings.SignUpsPerHour, Window = TimeSpan.FromHours(1)
            });
        }

        if (path.Equals(ApiRoutes.Captcha, StringComparison.OrdinalIgnoreCase))
        {
            return RateLimitPartition.GetFixedWindowLimiter("captcha:" + Client(context), _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 30, Window = TimeSpan.FromMinutes(1)
            });
        }

        // Stops the resend button being used to flood someone's inbox.
        if (path.Equals(ApiRoutes.ResendConfirmation, StringComparison.OrdinalIgnoreCase))
        {
            return RateLimitPartition.GetFixedWindowLimiter("resend:" + Client(context), _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 3, Window = TimeSpan.FromHours(1)
            });
        }

        if (HttpMethods.IsPost(context.Request.Method) && path.StartsWithSegments("/api/text"))
        {
            var who = context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? Client(context);
            return RateLimitPartition.GetFixedWindowLimiter("ai:" + who, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = settings.AiRequestsPerDay, Window = TimeSpan.FromDays(1)
            });
        }

        return RateLimitPartition.GetNoLimiter("other");
    });
    o.OnRejected = async (context, ct) =>
    {
        await context.HttpContext.RequestServices.GetRequiredService<AdminAlerts>().ClientRateLimitedAsync();
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        await context.HttpContext.Response.WriteAsJsonAsync(
            Result<object>.Fail("Too many requests. Wait a minute and try again.", ErrorKind.RateLimited), ct);
    };
});

var app = builder.Build();
await app.InitialiseAccountsAsync();

if (app.Environment.IsDevelopment()) app.UseWebAssemblyDebugging();

app.UseSecurityHeaders();
if (!app.Environment.IsDevelopment()) app.UseHsts();

app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.UseClientHeaderCheck();
app.UseMiddleware<TempFileCleanupMiddleware>();

app.MapHub<ProcessingHub>(ApiRoutes.Hub);
app.MapPdfEndpoints(ApiLimit);
app.MapTextEndpoints(ApiLimit, FeedbackLimit);
app.MapAccountEndpoints(AuthLimit);
app.MapStaticAssets().AllowAnonymous();

// Unknown API paths should be 404, not the Blazor page.
app.Map("/api/{**path}", () => Results.NotFound());
app.MapFallbackToFile("index.html");

app.Run();
