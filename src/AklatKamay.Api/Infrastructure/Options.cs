using AklatKamay.Shared.Contracts;

namespace AklatKamay.Api.Infrastructure;

/// <summary>The admin account created at startup when both Email and Password are set.</summary>
public sealed class AdminOptions
{
    public string Email { get; set; } = "";
    public string Password { get; set; } = "";
    public string Name { get; set; } = "Administrator";
}

public sealed class EmailOptions
{
    /// <summary>Development only: write codes to App_Data/codes.txt when there is no mail server.</summary>
    public bool TestMode { get; set; }
    public string Host { get; set; } = "";
    public int Port { get; set; } = 587;
    public string User { get; set; } = "";
    public string Password { get; set; } = "";
    public string From { get; set; } = "";
}

public sealed class AppOptions
{
    /// <summary>The address people use to reach the site. Password reset links start with it.</summary>
    public string DatabasePath { get; set; } = "App_Data/aklatkamay.db";
    public int AuthRequestsPerMinute { get; set; } = 10;
    public bool Captcha { get; set; } = true;
    /// <summary>New accounts one network address may make in an hour.</summary>
    public int SignUpsPerHour { get; set; } = 5;
    /// <summary>AI requests one account may make in a day, so one person cannot use up the free allowance.</summary>
    public int AiRequestsPerDay { get; set; } = 100;
}

public sealed class JobOptions
{
    public string TempDirectory { get; set; } = "";
    public int FileTtlMinutes { get; set; } = 10;
    public int MaxConcurrentJobs { get; set; } = 4;
    public int RequestsPerMinute { get; set; } = 30;
}

public sealed class ProviderOptions
{
    public ProviderKind[] Order { get; set; } = [];
    public GeminiOptions Gemini { get; set; } = new();
    public OllamaOptions Ollama { get; set; } = new();

    public sealed class GeminiOptions
    {
        public string ApiKey { get; set; } = "";
        public string Model { get; set; } = "gemini-flash-latest";
        public string BaseUrl { get; set; } = "https://generativelanguage.googleapis.com/";
    }

    public sealed class OllamaOptions
    {
        public bool Enabled { get; set; } = true;
        public string Model { get; set; } = "llama3.2";
        public string BaseUrl { get; set; } = "http://localhost:11434/";
    }
}

public sealed class Web3FormsOptions
{
    public string AccessKey { get; set; } = "";

    /// <summary>Server-sent alerts need a paid Web3Forms plan with this server's IP allow-listed.</summary>
    public bool AdminAlertsEnabled { get; set; }

    public int AlertCooldownMinutes { get; set; } = 30;
}
