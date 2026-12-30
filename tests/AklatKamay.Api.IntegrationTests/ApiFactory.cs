using AklatKamay.Api.Services;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using AklatKamay.Shared.Common;
using AklatKamay.Shared.Contracts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace AklatKamay.Api.IntegrationTests;

/// <summary>Real app in memory, with its own temp folder and no external services.</summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    public const string AdminEmail = "admin@test.local";
    public const string AdminPassword = "correct-horse-battery";
    public const string Password = "customer-password";

    public FakeEmail Email { get; } = new();
    private string DatabaseDirectory => TempDirectory + "-db";

    public string TempDirectory { get; } = Path.Combine(Path.GetTempPath(), "aklatkamay-tests", Guid.NewGuid().ToString("N"));

    protected virtual int RequestsPerMinute => 1000;
    protected virtual bool Captcha => false;
    protected virtual int SignUpsPerHour => 1000;
    protected virtual int AiRequestsPerDay => 1000;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Admin:Email", AdminEmail);
        builder.UseSetting("Admin:Password", AdminPassword);
        builder.UseSetting("App:DatabasePath", Path.Combine(DatabaseDirectory, "test.db"));
        builder.UseSetting("App:AuthRequestsPerMinute", "1000");
        builder.UseSetting("App:Captcha", Captcha.ToString());
        builder.UseSetting("App:SignUpsPerHour", SignUpsPerHour.ToString());
        builder.UseSetting("App:AiRequestsPerDay", AiRequestsPerDay.ToString());
        builder.ConfigureTestServices(s => s.AddSingleton<IAccountEmail>(Email));
        builder.UseSetting("Jobs:TempDirectory", TempDirectory);
        builder.UseSetting("Jobs:RequestsPerMinute", RequestsPerMinute.ToString());
        builder.UseSetting("Providers:Gemini:ApiKey", "");
        builder.UseSetting("Providers:Ollama:Enabled", "false");
        builder.UseSetting("Web3Forms:AccessKey", "");
        builder.UseSetting("GEMINI_API_KEY", "");
        builder.UseSetting("WEB3FORMS_ACCESS_KEY", "");
    }

    public string[] TempFiles() => Directory.Exists(TempDirectory) ? Directory.GetFiles(TempDirectory) : [];

    protected override void ConfigureClient(HttpClient client)
    {
        base.ConfigureClient(client);
        client.DefaultRequestHeaders.Add(ApiHeaders.Client, "1");
    }

    /// <summary>A client signed in as a brand new customer.</summary>
    public HttpClient SignedInClient(string? email = null)
    {
        var client = CreateClient();
        var body = new RegisterRequest { Name = "Test", Email = email ?? NewEmail(), Password = Password };
        Task.Run(async () => (await client.PostAsJsonAsync(ApiRoutes.Register, body, AppJson.Options)).EnsureSuccessStatusCode())
            .GetAwaiter().GetResult();
        return client;
    }

    public static string NewEmail() => $"{Guid.NewGuid():N}@test.local";

    public async Task<HttpClient> AdminClient()
    {
        var client = CreateClient();
        var body = new LoginRequest { Email = AdminEmail, Password = AdminPassword };
        (await client.PostAsJsonAsync(ApiRoutes.Login, body, AppJson.Options)).EnsureSuccessStatusCode();
        return client;
    }

    public async Task<string> Cookie(bool admin = false)
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var response = admin
            ? await client.PostAsJsonAsync(ApiRoutes.Login, new LoginRequest { Email = AdminEmail, Password = AdminPassword }, AppJson.Options)
            : await client.PostAsJsonAsync(ApiRoutes.Register, new RegisterRequest { Name = "Test", Email = NewEmail(), Password = Password }, AppJson.Options);
        response.EnsureSuccessStatusCode();
        return response.Headers.GetValues("Set-Cookie").First().Split(';')[0];
    }

    public HubConnection Hub(string? cookie = null) => new HubConnectionBuilder()
        .WithUrl(new Uri(Server.BaseAddress, ApiRoutes.Hub), o =>
        {
            o.Transports = HttpTransportType.LongPolling;
            o.HttpMessageHandlerFactory = _ => Server.CreateHandler();
            if (cookie is not null) o.Headers["Cookie"] = cookie;
        })
        .AddJsonProtocol(o => o.PayloadSerializerOptions = new(AppJson.Options))
        .Build();

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        foreach (var folder in new[] { TempDirectory, DatabaseDirectory })
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }
}

public sealed class FakeEmail : IAccountEmail
{
    public List<(string To, string Code)> Sent { get; } = [];
    public bool IsConfigured { get; set; }

    public Task SendConfirmationAsync(string to, string code, CancellationToken ct) => SendPasswordResetAsync(to, code, ct);

    public Task SendPasswordResetAsync(string to, string code, CancellationToken ct)
    {
        Sent.Add((to, code));
        return Task.CompletedTask;
    }
}

internal static class TestFiles
{
    public static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAgAAAAECAYAAACzzX7wAAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAJcEhZcwAADsMAAA7DAcdvqGQAAAAcSURBVBhXY2BoaPiPF2MVRMZYBZExVkE4bvgPAElkP+GTMmvEAAAAAElFTkSuQmCC");

    public static byte[] Pdf(int pages)
    {
        using var document = new PdfDocument();
        for (var i = 0; i < pages; i++) document.AddPage();
        using var stream = new MemoryStream();
        document.Save(stream, false);
        return stream.ToArray();
    }

    public static PdfDocument Open(byte[] bytes) => PdfReader.Open(new MemoryStream(bytes), PdfDocumentOpenMode.Import);

    public static async Task<HttpResponseMessage> PostFiles(
        this HttpClient client, string route, IEnumerable<byte[]> files, Guid? jobId = null, params (string Key, string Value)[] fields)
    {
        var form = new MultipartFormDataContent();
        foreach (var (key, value) in fields) form.Add(new StringContent(value), key);
        foreach (var file in files)
        {
            var part = new ByteArrayContent(file);
            part.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            form.Add(part, "files", "upload");
        }

        var request = new HttpRequestMessage(HttpMethod.Post, route) { Content = form };
        if (jobId is { } id) request.Headers.Add(ApiHeaders.JobId, id.ToString());
        return await client.SendAsync(request);
    }

    public static async Task<Result<T>> Read<T>(this HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<Result<T>>(AppJson.Options))!;
}
