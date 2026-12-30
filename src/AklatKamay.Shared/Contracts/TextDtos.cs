using System.ComponentModel.DataAnnotations;
using AklatKamay.Shared.Common;

namespace AklatKamay.Shared.Contracts;

public abstract class TextRequestBase
{
    [Required(ErrorMessage = "Enter some text first.")]
    [StringLength(Limits.MaxTextChars, ErrorMessage = "Text is limited to 20,000 characters.")]
    public string Text { get; set; } = "";

    [EnumDataType(typeof(ProviderKind))]
    public ProviderKind Provider { get; set; } = ProviderKind.Auto;
}

public sealed class ParaphraseRequest : TextRequestBase
{
    [EnumDataType(typeof(ParaphraseMode))]
    public ParaphraseMode Mode { get; set; }
}

public sealed class SummarizeRequest : TextRequestBase
{
    [EnumDataType(typeof(SummaryFormat))]
    public SummaryFormat Format { get; set; }
}

public sealed class GrammarRequest : TextRequestBase;

public sealed class TranslateRequest : TextRequestBase
{
    [EnumDataType(typeof(TargetLanguage))]
    public TargetLanguage Language { get; set; }
}

public sealed class HumanizeRequest : TextRequestBase;

public sealed class DetectRequest : TextRequestBase, IValidatableObject
{
    public const int MinLength = 200;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Text.Trim().Length < MinLength)
        {
            yield return new ValidationResult($"Paste at least {MinLength} characters. Short text cannot be judged.", [nameof(Text)]);
        }
    }
}

public sealed class CreateRequest : TextRequestBase
{
    [EnumDataType(typeof(CreateType))]
    public CreateType Type { get; set; }
}

public sealed record TextResultDto(string Output, ProviderKind Provider, bool UsedFallback);

public sealed record GrammarIssueDto(string Original, string Suggestion, string Explanation);

public sealed record GrammarResultDto(
    string CorrectedText,
    IReadOnlyList<GrammarIssueDto> Issues,
    ProviderKind Provider,
    bool UsedFallback);

public sealed record ProviderStatusDto(ProviderKind Provider, bool Configured, string Description);
