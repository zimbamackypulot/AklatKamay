using AklatKamay.Shared.Text;

namespace AklatKamay.UnitTests;

public class CitationServiceTests
{
    private readonly CitationService _citations = new();

    private static readonly CitationSource Book = new()
    {
        Type = SourceType.Book,
        Authors = [new Author("Jose", "Rizal")],
        Title = "Noli Me Tangere",
        Year = 1887,
        Publisher = "Berliner Buchdruckerei"
    };

    private static readonly CitationSource Article = new()
    {
        Type = SourceType.JournalArticle,
        Authors = [new Author("Maria Clara", "Santos"), new Author("Juan", "Cruz")],
        Title = "Reading habits",
        Year = 2020,
        ContainerTitle = "Journal of Literacy",
        Volume = "12",
        Issue = "3",
        Pages = "10-24",
        Doi = "10.1000/xyz"
    };

    [Theory]
    [InlineData(CitationStyle.Apa, "Rizal, J. (1887). Noli Me Tangere. Berliner Buchdruckerei.")]
    [InlineData(CitationStyle.Mla, "Rizal, Jose. Noli Me Tangere. Berliner Buchdruckerei, 1887.")]
    [InlineData(CitationStyle.Chicago, "Rizal, Jose. Noli Me Tangere. Berliner Buchdruckerei, 1887.")]
    public void Formats_books(CitationStyle style, string expected) =>
        Assert.Equal(expected, _citations.Format(Book, style).PlainText);

    [Theory]
    [InlineData(CitationStyle.Apa,
        "Santos, M. C., & Cruz, J. (2020). Reading habits. Journal of Literacy, 12(3), 10–24. https://doi.org/10.1000/xyz")]
    [InlineData(CitationStyle.Mla,
        "Santos, Maria Clara, and Juan Cruz. “Reading habits.” Journal of Literacy, vol. 12, no. 3, 2020, pp. 10–24, https://doi.org/10.1000/xyz.")]
    [InlineData(CitationStyle.Chicago,
        "Santos, Maria Clara, and Juan Cruz. “Reading habits.” Journal of Literacy 12, no. 3 (2020): 10–24. https://doi.org/10.1000/xyz.")]
    public void Formats_journal_articles(CitationStyle style, string expected) =>
        Assert.Equal(expected, _citations.Format(Article, style).PlainText);

    [Theory]
    [InlineData(CitationStyle.Apa, "Guide to PDFs. (2024, March 5). Example Site. https://example.org/a")]
    [InlineData(CitationStyle.Mla, "“Guide to PDFs.” Example Site, 5 Mar. 2024, https://example.org/a.")]
    [InlineData(CitationStyle.Chicago, "“Guide to PDFs.” Example Site. March 5, 2024. https://example.org/a.")]
    public void Formats_web_pages_without_an_author(CitationStyle style, string expected)
    {
        var page = new CitationSource
        {
            Type = SourceType.Website,
            Title = "Guide to PDFs",
            ContainerTitle = "Example Site",
            Date = new DateOnly(2024, 3, 5),
            Url = "https://example.org/a"
        };

        Assert.Equal(expected, _citations.Format(page, style).PlainText);
    }

    [Fact]
    public void Italicizes_the_book_title() =>
        Assert.Contains(_citations.Format(Book, CitationStyle.Apa).Runs, r => r is { Italic: true, Text: "Noli Me Tangere" });

    [Fact]
    public void Apa_marks_a_missing_date() =>
        Assert.Contains("(n.d.)", _citations.Format(Book with { Year = null }, CitationStyle.Apa).PlainText);

    [Fact]
    public void Mla_uses_et_al_for_three_or_more_authors()
    {
        var source = Book with { Authors = [new("A", "One"), new("B", "Two"), new("C", "Three")] };

        Assert.StartsWith("One, A, et al.", _citations.Format(source, CitationStyle.Mla).PlainText);
    }

    [Fact]
    public void Requires_a_title() =>
        Assert.ThrowsAny<ArgumentException>(() => _citations.Format(Book with { Title = " " }, CitationStyle.Apa));
}
