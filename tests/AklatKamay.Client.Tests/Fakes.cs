using AklatKamay.Client.Services;
using AklatKamay.Shared.Common;
using AklatKamay.Shared.Contracts;
using AklatKamay.Shared.Images;
using Microsoft.AspNetCore.Components;
using AklatKamay.Shared.Text;
using Bunit;
using Microsoft.Extensions.DependencyInjection;

namespace AklatKamay.Client.Tests;

public sealed class FakeApi : IAklatApi
{
    public List<(string Route, int Files, IReadOnlyDictionary<string, string> Fields, Guid JobId)> PdfCalls { get; } = [];
    public List<(TextRequestBase Request, string? Key)> TextCalls { get; } = [];
    public Result<TextResultDto> TextReply { get; set; } = Result<TextResultDto>.Ok(new("rewritten text", ProviderKind.Gemini, false));

    public Task<Result<DownloadTicketDto>> ProcessPdfAsync(string route, IReadOnlyList<UploadFile> files, IReadOnlyDictionary<string, string> fields, Guid jobId)
    {
        PdfCalls.Add((route, files.Count, fields, jobId));
        return Task.FromResult(Result<DownloadTicketDto>.Ok(new(jobId, "/api/files/token", "out.pdf", 10, 20)));
    }

    public Task<Result<ExtractedTextDto>> ExtractTextAsync(UploadFile file, Guid jobId) =>
        Task.FromResult(Result<ExtractedTextDto>.Ok(new("text from the pdf", 1, false)));

    public Task<Result<TextResultDto>> ParaphraseAsync(ParaphraseRequest request, Guid jobId, string? geminiKey) => Text(request, geminiKey);

    public Task<Result<TextResultDto>> SummarizeAsync(SummarizeRequest request, Guid jobId, string? geminiKey) => Text(request, geminiKey);

    public Task<Result<GrammarResultDto>> CheckGrammarAsync(GrammarRequest request, Guid jobId, string? geminiKey) =>
        Task.FromResult(Result<GrammarResultDto>.Ok(new("I have a dog.", [new("has", "have", "agreement")], ProviderKind.Ollama, false)));

    public Task<Result<TextResultDto>> TranslateAsync(TranslateRequest request, Guid jobId, string? geminiKey) => Text(request, geminiKey);

    public Task<Result<TextResultDto>> HumanizeAsync(HumanizeRequest request, Guid jobId, string? geminiKey) => Text(request, geminiKey);

    public Task<Result<TextResultDto>> DetectAsync(DetectRequest request, Guid jobId, string? geminiKey) => Text(request, geminiKey);

    public Task<Result<TextResultDto>> CreateAsync(CreateRequest request, Guid jobId, string? geminiKey) => Text(request, geminiKey);

    public Task<Result<bool>> SendFeedbackAsync(ContactFormDto form) => Task.FromResult(Result<bool>.Ok(true));

    public string AbsoluteUrl(string relative) => "http://test" + relative;

    private Task<Result<TextResultDto>> Text(TextRequestBase request, string? key)
    {
        TextCalls.Add((request, key));
        return Task.FromResult(TextReply);
    }
}

public sealed class FakeJobHub : IJobHubClient
{
    public List<Guid> Joined { get; } = [];
    public event Action<JobProgressDto>? ProgressChanged;

    public Task<bool> JoinAsync(Guid jobId)
    {
        Joined.Add(jobId);
        return Task.FromResult(true);
    }

    public Task LeaveAsync(Guid jobId) => Task.CompletedTask;
    public void Push(JobProgressDto progress) => ProgressChanged?.Invoke(progress);
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

public sealed class FakeAdminHub : IAdminHubClient
{
    public event Action<AdminTelemetryDto>? TelemetryReceived;
    public event Action<bool>? ConnectionChanged;

    public bool Refuse { get; set; }

    public Task<Result<AdminTelemetryDto>> ConnectAsync() => Task.FromResult(!Refuse
        ? Result<AdminTelemetryDto>.Ok(Telemetry(total: 1))
        : Result<AdminTelemetryDto>.Fail("Access denied."));

    public Task DisconnectAsync() => Task.CompletedTask;
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    public void Push(AdminTelemetryDto data) => TelemetryReceived?.Invoke(data);
    public void Drop() => ConnectionChanged?.Invoke(false);

    public static AdminTelemetryDto Telemetry(int total) => new(
        [new AdminJobDto("abcd1234", JobKind.Merge, JobStatus.Processing, null, DateTimeOffset.UtcNow, null)],
        [], total, 0, 0, 0, 120, 0, 0, 3, 1, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
}

public sealed class FakeBrowser : IBrowser
{
    public List<(string Url, string Name)> Downloads { get; } = [];
    public Task DownloadAsync(string url, string fileName) { Downloads.Add((url, fileName)); return Task.CompletedTask; }
    public List<(string Name, byte[] Content)> Saved { get; } = [];
    public Task SaveFileAsync(string fileName, string contentType, byte[] content) { Saved.Add((fileName, content)); return Task.CompletedTask; }
    public Task<PdfPreview?> PreviewPdfAsync(byte[] pdf) => Task.FromResult<PdfPreview?>(new(3, []));
    public Task<bool> CopyAsync(string text) => Task.FromResult(true);
    public RenderedPage[]? Pages { get; set; } = [new([1, 2, 3], 100, 140), new([4, 5, 6], 100, 140)];
    public Task<RenderedPage[]?> RenderPdfAsync(byte[] pdf, string type, int maxPages) => Task.FromResult(Pages);
    public int Prints { get; private set; }
    public Task PrintAsync() { Prints++; return Task.CompletedTask; }
    public Dictionary<string, string> Drafts { get; } = [];
    public Task SaveDraftAsync(string key, string value) { Drafts[key] = value; return Task.CompletedTask; }
    public Task<string?> LoadDraftAsync(string key) => Task.FromResult(Drafts.GetValueOrDefault(key));
    public List<ImageEdit> Edits { get; } = [];
    public int OutputSize { get; set; } = 3;
    public Task<ImageInfo?> ReadImageAsync(byte[] content, string type) => Task.FromResult<ImageInfo?>(new(400, 200, "data:,"));
    public Task<double> WidthOfAsync(ElementReference element) => Task.FromResult(200.0);

    public Task<ImageOutput?> EditImageAsync(byte[] content, string type, ImageEdit edit)
    {
        Edits.Add(edit);
        return Task.FromResult<ImageOutput?>(new(new byte[OutputSize], edit.Type));
    }
}

public sealed class FakeSender : IFeedbackSender
{
    public List<ContactFormDto> Sent { get; } = [];
    public Result<bool> Reply { get; set; } = Result<bool>.Ok(true);
    public Task<Result<bool>> SendAsync(ContactFormDto form) { Sent.Add(form); return Task.FromResult(Reply); }
}

public sealed class FakeAccount : IAccountApi
{
    public UserDto? User { get; set; }
    public List<object> Calls { get; } = [];
    public Result<UserDto> LoginReply { get; set; } = Result<UserDto>.Ok(new("Ana", "ana@test.local", false));
    public bool EmailConfigured { get; set; } = true;
    public List<AdminUserDto> Users { get; } =
    [
        new("1", "Admin", "admin@test.local", true, false, DateTimeOffset.UtcNow),
        new("2", "Ben", "ben@test.local", false, false, DateTimeOffset.UtcNow)
    ];

    private Task<T> Record<T>(object call, T reply)
    {
        Calls.Add(call);
        return Task.FromResult(reply);
    }

    public Task<UserDto?> MeAsync() => Task.FromResult(User);
    public Task<CaptchaDto?> CaptchaAsync() => Task.FromResult<CaptchaDto?>(new("picture-1", "data:,"));
    public Task<Result<TwoStepSetupDto>> SetupTwoStepAsync() => Record("setup", Result<TwoStepSetupDto>.Ok(new("ABCDEFGH", "otpauth://x")));
    public Task<Result<string[]>> EnableTwoStepAsync(TwoStepCodeRequest request) => Record(request, Result<string[]>.Ok(["aaaaa-bbbbb"]));
    public Task<Result<bool>> DisableTwoStepAsync(DeleteAccountRequest request) => Record(request, Result<bool>.Ok(true));
    public bool MustConfirm { get; set; }
    public Task<Result<RegisterResultDto>> RegisterAsync(RegisterRequest request) =>
        Record(request, Result<RegisterResultDto>.Ok(new(MustConfirm ? null : LoginReply.Value, MustConfirm)));
    public Task<Result<bool>> ConfirmEmailAsync(ConfirmEmailRequest request) => Record(request, Result<bool>.Ok(true));
    public Task<Result<ForgotPasswordDto>> ResendConfirmationAsync(ForgotPasswordRequest request) =>
        Record(request, Result<ForgotPasswordDto>.Ok(new(true)));
    public Task<Result<UserDto>> LoginAsync(LoginRequest request) => Record(request, LoginReply);
    public Task LogoutAsync() => Record("logout", true);
    public Task<Result<ForgotPasswordDto>> ForgotPasswordAsync(ForgotPasswordRequest request) =>
        Record(request, Result<ForgotPasswordDto>.Ok(new(EmailConfigured)));
    public Task<Result<bool>> ResetPasswordAsync(ResetPasswordRequest request) => Record(request, Result<bool>.Ok(true));
    public Task<Result<UserDto>> UpdateProfileAsync(UpdateProfileRequest request) => Record(request, LoginReply);
    public Task<Result<bool>> ChangePasswordAsync(ChangePasswordRequest request) => Record(request, Result<bool>.Ok(true));
    public Task<Result<bool>> DeleteAccountAsync(DeleteAccountRequest request) => Record(request, Result<bool>.Ok(true));
    public Task<Result<AdminDashboardDto>> DashboardAsync() => Task.FromResult(Result<AdminDashboardDto>.Ok(new(
        4, 1, [DateTimeOffset.Now, DateTimeOffset.Now], [Users[1]], 9, 2, DateTimeOffset.Now,
        [new(JobKind.Merge, 6), new(JobKind.Detect, 3)], [new(ProviderKind.Gemini, true, "Gemini")], false)));

    public Task<Result<AdminUserDto[]>> UsersAsync() => Task.FromResult(Result<AdminUserDto[]>.Ok([.. Users]));
    public Task<Result<bool>> SetDisabledAsync(string id, bool disabled) => Record($"disable {id} {disabled}", Result<bool>.Ok(true));

    public Task<Result<bool>> DeleteUserAsync(string id)
    {
        Users.RemoveAll(u => u.Id == id);
        return Record($"delete {id}", Result<bool>.Ok(true));
    }
}

public abstract class StudioTest : BunitContext
{
    protected FakeApi Api { get; } = new();
    protected FakeJobHub Hub { get; } = new();
    protected FakeAdminHub AdminHub { get; } = new();
    protected FakeBrowser Browser { get; } = new();
    protected FakeSender Sender { get; } = new();
    protected FakeAccount Account { get; } = new();

    protected StudioTest()
    {
        Services.AddSingleton<IAklatApi>(Api);
        Services.AddSingleton<IJobHubClient>(Hub);
        Services.AddSingleton<IAdminHubClient>(AdminHub);
        Services.AddSingleton<IBrowser>(Browser);
        Services.AddSingleton<IFeedbackSender>(Sender);
        Services.AddSingleton<IAccountApi>(Account);
        Services.AddSingleton<ICitationService, CitationService>();
    }
}
