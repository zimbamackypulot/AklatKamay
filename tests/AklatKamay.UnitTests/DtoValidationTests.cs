using AklatKamay.Shared.Common;
using AklatKamay.Shared.Contracts;

namespace AklatKamay.UnitTests;

public class DtoValidationTests
{
    private static ContactFormDto Form() => new() { Message = "Something useful to say." };

    [Fact]
    public void A_message_is_enough() => Assert.Null(Validation.FirstError(Form()));

    [Theory]
    [InlineData("")]
    [InlineData("short")]
    public void Rejects_a_missing_or_short_message(string message)
    {
        var form = Form();
        form.Message = message;

        Assert.NotNull(Validation.FirstError(form));
    }

    [Fact]
    public void Rejects_a_bad_email()
    {
        var form = Form();
        form.Email = "not-an-email";

        Assert.Contains("email", Validation.FirstError(form));
    }

    [Fact]
    public void Rejects_oversized_text_and_unknown_enum_values()
    {
        Assert.NotNull(Validation.FirstError(new ParaphraseRequest { Text = new string('a', Limits.MaxTextChars + 1) }));
        Assert.NotNull(Validation.FirstError(new ParaphraseRequest { Text = "ok", Mode = (ParaphraseMode)99 }));
        Assert.NotNull(Validation.FirstError(new SummarizeRequest { Text = "" }));
        Assert.Null(Validation.FirstError(new GrammarRequest { Text = "ok" }));
    }
}
