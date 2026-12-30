using AklatKamay.Shared.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;

namespace AklatKamay.UnitTests;

public class PptxWriterTests
{
    [Fact]
    public void Reads_common_outline_styles()
    {
        var slides = PptxWriter.ParseOutline("# Reading\n- Why\n* How\n\n**Slide 2: Next steps**\n1. Practice\nAsk for help");

        Assert.Equal(["Reading", "Next steps"], slides.Select(s => s.Title));
        Assert.Equal(["Why", "How"], slides[0].Bullets);
        Assert.Equal(["Practice", "Ask for help"], slides[1].Bullets);
    }

    [Fact]
    public void A_crowded_slide_continues_on_the_next()
    {
        var slides = PptxWriter.ParseOutline("# Long\n" + string.Join('\n', Enumerable.Range(1, 8).Select(i => $"- point {i}")));

        Assert.Equal(["Long", "Long (continued)"], slides.Select(s => s.Title));
        Assert.Equal(8, slides.Sum(s => s.Bullets.Count));
    }

    [Fact]
    public void Produces_a_schema_valid_presentation_with_awkward_text()
    {
        var slides = PptxWriter.ParseOutline("# A & B <tags> \"quotes\" \u0001 🎉\n- x < y & z\n# Title only\n# Last\n- done");

        using var document = PresentationDocument.Open(new MemoryStream(PptxWriter.Create(slides)), false);
        var errors = new OpenXmlValidator(FileFormatVersions.Office2019).Validate(document)
            .Select(e => $"{e.Part?.Uri} {e.Description}").ToList();

        Assert.Empty(errors);
        var parts = document.PresentationPart!;
        Assert.Equal(3, parts.SlideParts.Count());
        Assert.Contains("x < y & z", string.Concat(parts.SlideParts.Select(p => p.Slide!.InnerText)));
    }

    [Fact]
    public void Needs_at_least_one_slide() => Assert.Throws<ArgumentException>(() => PptxWriter.Create([]));
}
