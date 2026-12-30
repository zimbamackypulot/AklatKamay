using System.Globalization;
using System.Text;

namespace AklatKamay.Shared.Text;

public enum CitationStyle { Apa, Mla, Chicago }

public enum SourceType { Book, JournalArticle, Website }

/// <summary>For an organization, put its name in <see cref="Last"/> and leave <see cref="First"/> empty.</summary>
public sealed record Author(string First, string Last);

public sealed record CitationSource
{
    public SourceType Type { get; init; }
    public IReadOnlyList<Author> Authors { get; init; } = [];
    public string Title { get; init; } = "";
    public int? Year { get; init; }
    public DateOnly? Date { get; init; }
    public DateOnly? AccessDate { get; init; }
    public string? Publisher { get; init; }
    public string? ContainerTitle { get; init; }
    public string? Volume { get; init; }
    public string? Issue { get; init; }
    public string? Pages { get; init; }
    public string? Url { get; init; }
    public string? Doi { get; init; }
}

public sealed record CitationRun(string Text, bool Italic = false);

public sealed record Citation(IReadOnlyList<CitationRun> Runs)
{
    public string PlainText => string.Concat(Runs.Select(r => r.Text));
}

public interface ICitationService
{
    Citation Format(CitationSource source, CitationStyle style);
}

/// <summary>APA 7th, MLA 9th and Chicago 18th (bibliography) reference entries. Titles are kept as typed.</summary>
public sealed class CitationService : ICitationService
{
    private static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-US");

    public Citation Format(CitationSource source, CitationStyle style)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source.Title);
        var authors = source.Authors.Where(a => !string.IsNullOrWhiteSpace(a.Last)).ToList();
        var builder = new Builder();

        switch (style)
        {
            case CitationStyle.Apa: Apa(source, authors, builder); break;
            case CitationStyle.Mla: Mla(source, authors, builder); break;
            case CitationStyle.Chicago: Chicago(source, authors, builder); break;
            default: throw new ArgumentOutOfRangeException(nameof(style));
        }

        return builder.Build();
    }

    private static void Apa(CitationSource s, List<Author> authors, Builder b)
    {
        var date = s.Type == SourceType.Website && s.Date is { } d
            ? d.ToString("yyyy, MMMM d", En)
            : YearOf(s)?.ToString(En) ?? "n.d.";
        var names = authors.Select(ApaName).ToList();
        if (names.Count > 20) names = [.. names.Take(19), "...", names[^1]];
        var authorText = names.Count switch
        {
            0 => "",
            1 => names[0],
            _ when names.Count > 2 && names[^2] == "..." => $"{string.Join(", ", names.Take(names.Count - 1))} {names[^1]}",
            _ => $"{string.Join(", ", names.Take(names.Count - 1))}, & {names[^1]}"
        };

        void Title() 
        {
            if (s.Type == SourceType.JournalArticle) b.Add(s.Title);
            else b.Italic(s.Title);
            b.Stop();
        }

        if (authorText.Length > 0)
        {
            b.Add(authorText).Stop().Add($" ({date}). ");
            Title();
        }
        else
        {
            Title();
            b.Add($" ({date}).");
        }

        if (s.Type == SourceType.JournalArticle && Has(s.ContainerTitle))
        {
            b.Add(" ").Italic(s.ContainerTitle!.Trim());
            if (Has(s.Volume)) b.Add(", ").Italic(s.Volume!.Trim());
            if (Has(s.Issue)) b.Add($"({s.Issue!.Trim()})");
            if (Has(s.Pages)) b.Add($", {EnDash(s.Pages!)}");
            b.Stop();
        }
        else if (s.Type == SourceType.Book && Has(s.Publisher))
        {
            b.Add($" {s.Publisher!.Trim()}").Stop();
        }
        else if (s.Type == SourceType.Website && Has(s.ContainerTitle))
        {
            b.Add($" {s.ContainerTitle!.Trim()}").Stop();
        }

        if (Link(s) is { } link) b.Add($" {link}");
    }

    private static void Mla(CitationSource s, List<Author> authors, Builder b)
    {
        if (authors.Count > 0)
        {
            var text = authors.Count switch
            {
                1 => Inverted(authors[0]),
                2 => $"{Inverted(authors[0])}, and {Natural(authors[1])}",
                _ => $"{Inverted(authors[0])}, et al."
            };
            b.Add(text).Stop().Add(" ");
        }

        if (s.Type == SourceType.Book)
        {
            b.Italic(s.Title).Stop();
            var details = Join(", ", s.Publisher, YearOf(s)?.ToString(En));
            if (details.Length > 0) b.Add($" {details}").Stop();
            if (Link(s) is { } bookLink) b.Add($" {bookLink}").Stop();
            return;
        }

        b.Quoted(s.Title, '.').Add(" ");
        if (Has(s.ContainerTitle)) b.Italic(s.ContainerTitle!.Trim()).Add(", ");

        var parts = s.Type == SourceType.JournalArticle
            ? Join(", ",
                Has(s.Volume) ? $"vol. {s.Volume!.Trim()}" : null,
                Has(s.Issue) ? $"no. {s.Issue!.Trim()}" : null,
                YearOf(s)?.ToString(En),
                Has(s.Pages) ? $"pp. {EnDash(s.Pages!)}" : null,
                Link(s))
            : Join(", ", s.Date is { } d ? MlaDate(d) : s.Year?.ToString(En), Link(s));
        b.Add(parts).Stop();

        if (s.Type == SourceType.Website && s.AccessDate is { } accessed) b.Add($" Accessed {MlaDate(accessed)}.");
    }

    private static void Chicago(CitationSource s, List<Author> authors, Builder b)
    {
        if (authors.Count > 0)
        {
            var names = authors.Select((a, i) => i == 0 ? Inverted(a) : Natural(a)).ToList();
            var text = names.Count switch
            {
                1 => names[0],
                > 6 => $"{string.Join(", ", names.Take(3))}, et al.",
                _ => $"{string.Join(", ", names.Take(names.Count - 1))}, and {names[^1]}"
            };
            b.Add(text).Stop().Add(" ");
        }

        switch (s.Type)
        {
            case SourceType.Book:
                b.Italic(s.Title).Stop();
                var details = Join(", ", s.Publisher, YearOf(s)?.ToString(En) ?? "n.d.");
                b.Add($" {details}").Stop();
                break;

            case SourceType.JournalArticle:
                b.Quoted(s.Title, '.').Add(" ");
                if (Has(s.ContainerTitle)) b.Italic(s.ContainerTitle!.Trim());
                if (Has(s.Volume)) b.Add($" {s.Volume!.Trim()}");
                if (Has(s.Issue)) b.Add($", no. {s.Issue!.Trim()}");
                b.Add($" ({YearOf(s)?.ToString(En) ?? "n.d."})");
                if (Has(s.Pages)) b.Add($": {EnDash(s.Pages!)}");
                b.Stop();
                break;

            default:
                b.Quoted(s.Title, '.');
                if (Has(s.ContainerTitle)) b.Add($" {s.ContainerTitle!.Trim()}").Stop();
                if (s.Date is { } published) b.Add($" {published.ToString("MMMM d, yyyy", En)}.");
                else if (s.AccessDate is { } accessed) b.Add($" Accessed {accessed.ToString("MMMM d, yyyy", En)}.");
                break;
        }

        if (Link(s) is { } link) b.Add($" {link}").Stop();
    }

    private static int? YearOf(CitationSource s) => s.Date?.Year ?? s.Year;

    private static bool Has(string? value) => !string.IsNullOrWhiteSpace(value);

    private static string? Link(CitationSource s)
    {
        if (Has(s.Doi))
        {
            var doi = s.Doi!.Trim();
            var at = doi.IndexOf("10.", StringComparison.Ordinal);
            return $"https://doi.org/{(at >= 0 ? doi[at..] : doi)}";
        }

        return Has(s.Url) ? s.Url!.Trim() : null;
    }

    private static string ApaName(Author a)
    {
        if (!Has(a.First)) return a.Last.Trim();
        var initials = a.First.Split([' ', '.'], StringSplitOptions.RemoveEmptyEntries)
            .Select(part => string.Join("-", part.Split('-', StringSplitOptions.RemoveEmptyEntries).Select(p => $"{p[0]}.")));
        return $"{a.Last.Trim()}, {string.Join(" ", initials)}";
    }

    private static string Inverted(Author a) => Has(a.First) ? $"{a.Last.Trim()}, {a.First.Trim()}" : a.Last.Trim();

    private static string Natural(Author a) => Has(a.First) ? $"{a.First.Trim()} {a.Last.Trim()}" : a.Last.Trim();

    private static string MlaDate(DateOnly d)
    {
        string[] months = ["Jan.", "Feb.", "Mar.", "Apr.", "May", "June", "July", "Aug.", "Sept.", "Oct.", "Nov.", "Dec."];
        return $"{d.Day} {months[d.Month - 1]} {d.Year}";
    }

    private static string EnDash(string pages) => pages.Trim().Replace('-', '–');

    private static string Join(string separator, params string?[] parts) =>
        string.Join(separator, parts.Where(Has).Select(p => p!.Trim()));

    private sealed class Builder
    {
        private readonly List<CitationRun> _runs = [];
        private readonly StringBuilder _current = new();
        private char _last;

        public Builder Add(string text)
        {
            _current.Append(text);
            if (text.Length > 0) _last = text[^1];
            return this;
        }

        public Builder Italic(string text)
        {
            Flush();
            var value = text.Trim();
            _runs.Add(new CitationRun(value, true));
            _last = value[^1];
            return this;
        }

        /// <summary>Adds a quoted title with the closing punctuation inside the quotes.</summary>
        public Builder Quoted(string title, char punctuation)
        {
            var value = title.Trim();
            var end = value[^1] is '.' or '?' or '!' ? "" : punctuation.ToString();
            return Add($"“{value}{end}”");
        }

        /// <summary>Ends with a period unless the text already ends in terminal punctuation.</summary>
        public Builder Stop() => _last is '.' or '?' or '!' ? this : Add(".");

        public Citation Build()
        {
            Flush();
            return new Citation(_runs);
        }

        private void Flush()
        {
            if (_current.Length == 0) return;
            _runs.Add(new CitationRun(_current.ToString()));
            _current.Clear();
        }
    }
}
