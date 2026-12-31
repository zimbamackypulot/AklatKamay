using AklatKamay.Shared.Common;
using AklatKamay.Shared.Office;
using UglyToad.PdfPig.Content;

namespace AklatKamay.Shared.Pdf;

/// <summary>
/// Recovers lines and columns from a PDF. A PDF stores letters at positions, not paragraphs or tables,
/// so this is a best guess and page design is lost.
/// </summary>
public static class PdfLayout
{
    private sealed record Piece(string Text, double Left, double Right);
    private sealed record Line(IReadOnlyList<Piece> Pieces, double Bottom, double Size)
    {
        public string Text => string.Join(" ", Pieces.Select(p => p.Text));
    }

    public static IReadOnlyList<Block> ToDocument(byte[] pdf)
    {
        var pages = Lines(pdf);
        var sizes = pages.SelectMany(p => p).Select(l => l.Size).Order().ToList();
        var usual = sizes[sizes.Count / 2];
        var blocks = new List<Block>();

        foreach (var lines in pages)
        {
            if (blocks.Count > 0) blocks.Add(new PageBreak());
            var text = "";
            var level = 0;
            Line? last = null;
            foreach (var line in lines)
            {
                var next = line.Size > usual * 1.5 ? 1 : line.Size > usual * 1.15 ? 2 : 0;
                var joins = last is not null && next == level && next == 0 && last.Bottom - line.Bottom < line.Size * 1.7;
                if (!joins && text.Length > 0)
                {
                    blocks.Add(Paragraph.Of(text, level));
                    text = "";
                }

                text = text.Length == 0 ? line.Text : $"{text} {line.Text}";
                level = next;
                last = line;
            }

            if (text.Length > 0) blocks.Add(Paragraph.Of(text, level));
        }

        return blocks;
    }

    /// <summary>One sheet per page. Text starting at about the same distance from the left shares a column.</summary>
    public static IReadOnlyList<Sheet> ToSheets(byte[] pdf) => [.. Lines(pdf).Select((lines, page) =>
    {
        var columns = new List<double>();
        foreach (var left in lines.SelectMany(l => l.Pieces).Select(p => p.Left).Order())
            if (columns.Count == 0 || left - columns[^1] > 18) columns.Add(left);

        var rows = lines.Select(line =>
        {
            var cells = Enumerable.Repeat("", columns.Count).ToArray();
            foreach (var piece in line.Pieces)
            {
                var index = Math.Max(0, columns.FindLastIndex(c => c <= piece.Left + 0.5));
                cells[index] = cells[index].Length == 0 ? piece.Text : $"{cells[index]} {piece.Text}";
            }

            return (IReadOnlyList<string>)cells;
        }).ToList();

        return new Sheet($"Page {page + 1}", rows);
    })];

    private static List<List<Line>> Lines(byte[] pdf)
    {
        List<List<Line>> pages;
        try
        {
            using var document = UglyToad.PdfPig.PdfDocument.Open(pdf);
            if (document.NumberOfPages > Limits.MaxPages) throw new PdfOperationException("Too many pages.");
            pages = [.. document.GetPages().Select(PageLines)];
        }
        catch (Exception ex) when (ex is not (PdfOperationException or OutOfMemoryException))
        {
            throw new PdfOperationException("A file could not be read. It may be damaged, password-protected or not a PDF.");
        }

        return pages.Any(p => p.Count > 0) ? pages : throw new PdfOperationException("No selectable text found. Scanned pages need OCR.");
    }

    private static List<Line> PageLines(Page page)
    {
        var rows = new List<List<Word>>();
        foreach (var word in page.GetWords().Where(w => !string.IsNullOrWhiteSpace(w.Text)).OrderByDescending(w => w.Letters[0].StartBaseLine.Y))
        {
            var y = word.Letters[0].StartBaseLine.Y;
            if (rows.Count > 0 && Math.Abs(rows[^1][0].Letters[0].StartBaseLine.Y - y) < Math.Max(2, word.Letters[0].PointSize * 0.4)) rows[^1].Add(word);
            else rows.Add([word]);
        }

        return [.. rows.Select(row =>
        {
            var size = row.Max(w => w.Letters[0].PointSize);
            var pieces = new List<Piece>();
            foreach (var word in row.OrderBy(w => w.BoundingBox.Left))
            {
                // A gap much wider than a space means another column.
                if (pieces.Count > 0 && word.BoundingBox.Left - pieces[^1].Right < Math.Max(8, size * 0.9))
                    pieces[^1] = new Piece($"{pieces[^1].Text} {word.Text}", pieces[^1].Left, word.BoundingBox.Right);
                else pieces.Add(new Piece(word.Text, word.BoundingBox.Left, word.BoundingBox.Right));
            }

            return new Line(pieces, row[0].Letters[0].StartBaseLine.Y, size);
        })];
    }
}
