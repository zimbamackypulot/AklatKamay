using System.Text.Json.Serialization;
using AklatKamay.Shared.Common;

namespace AklatKamay.Shared.Contracts;

/// <summary>Wire format for https://api.web3forms.com/submit, used by both client and server senders.</summary>
public sealed record Web3FormsPayload(
    [property: JsonPropertyName("access_key")] string AccessKey,
    [property: JsonPropertyName("subject")] string Subject,
    [property: JsonPropertyName("from_name")] string FromName,
    [property: JsonPropertyName("message")] string Message,
    [property: JsonPropertyName("name"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Name = null,
    [property: JsonPropertyName("email"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Email = null,
    [property: JsonPropertyName("botcheck")] string BotCheck = "")
{
    public const string Endpoint = "https://api.web3forms.com/submit";

    public static string SubjectFor(FeedbackType type) => type switch
    {
        FeedbackType.BugReport => $"[{Brand.Name}][BUG] New bug report",
        FeedbackType.FeatureRequest => $"[{Brand.Name}][FEATURE] New feature request",
        _ => $"[{Brand.Name}][FEEDBACK] New feedback"
    };

    public static Web3FormsPayload FromForm(string accessKey, ContactFormDto form) => new(
        accessKey,
        SubjectFor(form.Type),
        $"{Brand.Name} app",
        form.Message.Trim(),
        string.IsNullOrWhiteSpace(form.Name) ? null : form.Name.Trim(),
        string.IsNullOrWhiteSpace(form.Email) ? null : form.Email.Trim());
}
