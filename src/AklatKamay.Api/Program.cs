using System.Security.Claims;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using AklatKamay.Api.Endpoints;
using AklatKamay.Api.Hubs;
using AklatKamay.Api.Infrastructure;
using AklatKamay.Api.Services;
using AklatKamay.Shared.Common;
using AklatKamay.Shared.Pdf;
using Microsoft.AspNetCore.HttpOverrides;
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
    // Picture requests write to the database, so they are limited too.
    o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        context.Request.Path.Equals(ApiRoutes.Captcha, StringComparison.OrdinalIgnoreCase)
            ? RateLimitPartition.GetFixedWindowLimiter("captcha:" + Client(context), _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 30, Window = TimeSpan.FromMinutes(1)
            })
            : RateLimitPartition.GetNoLimiter("other"));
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

// Behind a host's proxy, the visitor's address and https arrive in headers.
if (config.GetValue<bool>("App:TrustProxy"))
{
    var forwarded = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto };
    forwarded.KnownIPNetworks.Clear();
    forwarded.KnownProxies.Clear();
    app.UseForwardedHeaders(forwarded);
}

app.UseSecurityHeaders();
if (!app.Environment.IsDevelopment()) app.UseHsts();

app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.UseSharedLimits();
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
