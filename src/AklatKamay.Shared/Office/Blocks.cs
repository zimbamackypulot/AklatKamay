namespace AklatKamay.Shared.Office;

/// <summary>A small document model shared by the previews, the readers and the Word writer.</summary>
public abstract record Block;

public sealed record Run(string Text, bool Bold = false, bool Italic = false, bool Underline = false);

/// <summary>Level 0 is normal text; 1 to 3 are headings.</summary>
public sealed record Paragraph(IReadOnlyList<Run> Runs, int Level = 0, bool Bullet = false, bool Centered = false) : Block
{
    public static Paragraph Of(string text, int level = 0, bool bullet = false, bool bold = false, bool italic = false) =>
        new([new Run(text, bold, italic)], level, bullet);

    public string Text => string.Concat(Runs.Select(r => r.Text));
}

public sealed record Cell(IReadOnlyList<Block> Blocks)
{
    public static Cell Of(string text) => new([Paragraph.Of(text)]);
    public string Text => string.Join(" ", Blocks.OfType<Paragraph>().Select(p => p.Text));
}

/// <summary>Widths are shares of the page, e.g. 2 and 1.</summary>
public sealed record Table(IReadOnlyList<IReadOnlyList<Cell>> Rows, bool Borders = true, IReadOnlyList<int>? Widths = null) : Block;

/// <summary>Width and height are in screen pixels.</summary>
public sealed record Picture(byte[] Content, string ContentType, int Width, int Height, bool Round = false) : Block
{
    public string DataUri => $"data:{ContentType};base64,{Convert.ToBase64String(Content)}";
}

public sealed record PageBreak : Block;
