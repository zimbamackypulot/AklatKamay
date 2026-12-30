using System.ComponentModel.DataAnnotations;

namespace AklatKamay.Shared.Contracts;

public sealed class ContactFormDto : IValidatableObject
{
    [EnumDataType(typeof(FeedbackType))]
    public FeedbackType Type { get; set; } = FeedbackType.Feedback;

    [StringLength(100)]
    public string Name { get; set; } = "";

    /// <summary>Optional, only needed if the sender wants a reply.</summary>
    [StringLength(200)]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "Write a message first.")]
    [StringLength(4000, MinimumLength = 10, ErrorMessage = "Message must be 10 to 4,000 characters.")]
    public string Message { get; set; } = "";

    /// <summary>Honeypot. Humans never see this field, so any value means a bot.</summary>
    public string BotCheck { get; set; } = "";

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!string.IsNullOrWhiteSpace(Email) && !new EmailAddressAttribute().IsValid(Email))
        {
            yield return new ValidationResult("Enter a valid email address or leave it empty.", [nameof(Email)]);
        }
    }
}
