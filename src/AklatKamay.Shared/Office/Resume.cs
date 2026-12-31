namespace AklatKamay.Shared.Office;

/// <summary>What the resume form holds. Text areas take one entry per line.</summary>
public sealed class Resume
{
    public bool TwoColumns { get; set; } = true;
    public string Name { get; set; } = "";
    public string Title { get; set; } = "";
    public string Contacts { get; set; } = "";
    public string About { get; set; } = "";
    public string Experience { get; set; } = "";
    public string Education { get; set; } = "";
    public string Skills { get; set; } = "";
    public byte[]? Photo { get; set; }

    public IReadOnlyList<Block> Build()
    {
        var heading = new List<Block>();
        if (Name.Trim().Length > 0) heading.Add(Paragraph.Of(Name.Trim(), level: 1));
        if (Title.Trim().Length > 0) heading.Add(Paragraph.Of(Title.Trim(), italic: true));

        var side = new List<Block>();
        if (Photo is { Length: > 0 }) side.Add(new Picture(Photo, "image/jpeg", 140, 140, Round: true));
        Section(side, "Contact", Contacts, bullets: false);
        Section(side, "Skills", Skills, bullets: true);

        var main = new List<Block>();
        Section(main, "About me", About, bullets: false);
        Section(main, "Experience", Experience, bullets: false);
        Section(main, "Education", Education, bullets: false);

        if (!TwoColumns) return [.. heading, .. side.Where(b => b is not Picture), .. main];
        return [new Table([[new Cell([.. heading, .. main]), new Cell(side)]], Borders: false, Widths: [2, 1])];
    }

    private static void Section(List<Block> into, string title, string text, bool bullets)
    {
        var lines = text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length == 0) return;
        into.Add(Paragraph.Of(title, level: 2));
        // A line that starts with "-" or "•" is a bullet; the mark itself is not shown twice.
        into.AddRange(lines.Select(line => line[0] is '-' or '•'
            ? Paragraph.Of(line[1..].TrimStart(), bullet: true)
            : Paragraph.Of(line, bullet: bullets)));
    }
}
