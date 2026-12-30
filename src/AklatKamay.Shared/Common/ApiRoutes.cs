namespace AklatKamay.Shared.Common;

public static class Brand
{
    public const string Name = "AklatKamay";
    public const string Tagline = "Free Document & Text Utilite";
}

public static class ApiRoutes
{
    public const string Hub = "/hubs/processing";
    public const string PdfInspect = "/api/pdf/inspect";
    public const string PdfMerge = "/api/pdf/merge";
    public const string PdfSplit = "/api/pdf/split";
    public const string PdfRotate = "/api/pdf/rotate";
    public const string PdfImages = "/api/pdf/images-to-pdf";
    public const string PdfCompress = "/api/pdf/compress";
    public const string PdfExtractText = "/api/pdf/extract-text";
    public const string Files = "/api/files";
    public const string Paraphrase = "/api/text/paraphrase";
    public const string Summarize = "/api/text/summarize";
    public const string Grammar = "/api/text/grammar";
    public const string Translate = "/api/text/translate";
    public const string Humanize = "/api/text/humanize";
    public const string Detect = "/api/text/detect";
    public const string Create = "/api/text/create";
    public const string Providers = "/api/text/providers";
    public const string Feedback = "/api/feedback";

    public const string Register = "/api/auth/register";
    public const string Login = "/api/auth/login";
    public const string Logout = "/api/auth/logout";
    public const string Me = "/api/auth/me";
    public const string Captcha = "/api/auth/captcha";
    public const string TwoStepSetup = "/api/account/two-step/setup";
    public const string TwoStepEnable = "/api/account/two-step/enable";
    public const string TwoStepDisable = "/api/account/two-step/disable";
    public const string ConfirmEmail = "/api/auth/confirm-email";
    public const string ResendConfirmation = "/api/auth/resend-confirmation";
    public const string ForgotPassword = "/api/auth/forgot-password";
    public const string ResetPassword = "/api/auth/reset-password";
    public const string Profile = "/api/account/profile";
    public const string ChangePassword = "/api/account/password";
    public const string DeleteAccount = "/api/account/delete";
    public const string AdminUsers = "/api/admin/users";
    public const string AdminDashboard = "/api/admin/dashboard";
}

public static class ApiHeaders
{
    public const string JobId = "X-Job-Id";
    public const string GeminiKey = "X-Gemini-Api-Key";

    /// <summary>Required on every API write. Another website cannot add it without CORS permission.</summary>
    public const string Client = "X-AklatKamay";
}

public static class HubMethods
{
    public const string JoinJob = "JoinJob";
    public const string LeaveJob = "LeaveJob";
    public const string JoinAdmins = "JoinAdmins";
    public const string JobProgress = "JobProgress";
    public const string AdminTelemetry = "AdminTelemetry";
}

public static class HubGroups
{
    public const string Admins = "admins";
    public static string Job(Guid jobId) => $"job-{jobId:N}";
}

public static class Limits
{
    public const long MaxUploadBytes = 50 * 1024 * 1024;
    public const int MaxFiles = 30;
    public const int MaxPages = 2000;
    public const int MaxTextChars = 20_000;
}
