using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;

namespace AklatKamay.Shared.Office;

/// <summary>A problem with the chosen file, worded for the person who chose it.</summary>
public sealed class OfficeException(string message) : Exception(message);

/// <summary>Reads the text, tables and pictures of .docx, .xlsx and .pptx files. Page design is not kept.</summary>
public static class OfficeReader
{
    private const long MaxPartBytes = 40 * 1024 * 1024;
    private const int MaxBlocks = 20_000, MaxRows = 2_000, MaxColumns = 60;

    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private static readonly XNamespace S = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace Wp = "http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing";

    public static IReadOnlyList<Block> ReadDocx(byte[] file) => Read(file, zip =>
    {
        var body = Xml(zip, "word/document.xml").Root?.Element(W + "body") ?? throw Unreadable();
        var links = Links(zip, "word/document.xml");
        return WordBlocks(zip, body, links).Take(MaxBlocks).ToList();
    });

    public static IReadOnlyList<Block> ReadXlsx(byte[] file) => Read(file, zip =>
    {
        var shared = zip.GetEntry("xl/sharedStrings.xml") is null ? []
            : Xml(zip, "xl/sharedStrings.xml").Root!.Elements(S + "si").Select(si => string.Concat(si.Descendants(S + "t").Select(t => t.Value))).ToList();
        var dates = DateStyles(zip);
        var links = Links(zip, "xl/workbook.xml");
        var blocks = new List<Block>();

        foreach (var sheet in Xml(zip, "xl/workbook.xml").Root!.Element(S + "sheets")!.Elements(S + "sheet"))
        {
            if (!links.TryGetValue((string?)sheet.Attribute(R + "id") ?? "", out var path)) continue;
            var rows = new List<IReadOnlyList<Cell>>();
            var values = Xml(zip, path).Descendants(S + "row").Take(MaxRows).Select(row =>
            {
                var cells = new SortedDictionary<int, string>();
                var next = 0;
                foreach (var c in row.Elements(S + "c"))
                {
                    var column = Column((string?)c.Attribute("r")) ?? next;
                    next = column + 1;
                    if (column < MaxColumns) cells[column] = CellText(c, shared, dates);
                }

                return cells;
            }).ToList();

            var width = values.Count == 0 ? 0 : values.Max(v => v.Count == 0 ? 0 : v.Keys.Last() + 1);
            if (width == 0) continue;
            foreach (var row in values) rows.Add([.. Enumerable.Range(0, width).Select(i => Cell.Of(row.GetValueOrDefault(i, "")))]);

            if (blocks.Count > 0) blocks.Add(new PageBreak());
            blocks.Add(Paragraph.Of((string?)sheet.Attribute("name") ?? "Sheet", level: 2));
            blocks.Add(new Table(rows));
        }

        return blocks;
    });

    public static IReadOnlyList<Block> ReadPptx(byte[] file) => Read(file, zip =>
    {
        var links = Links(zip, "ppt/presentation.xml");
        var blocks = new List<Block>();
        foreach (var id in Xml(zip, "ppt/presentation.xml").Descendants(P + "sldId"))
        {
            if (!links.TryGetValue((string?)id.Attribute(R + "id") ?? "", out var path)) continue;
            if (blocks.Count > 0) blocks.Add(new PageBreak());
            var pictures = Links(zip, path);
            var tree = Xml(zip, path).Descendants(P + "spTree").FirstOrDefault();
            if (tree is null) continue;

            foreach (var element in tree.Descendants().Where(e => e.Name == P + "sp" || e.Name == P + "pic" || e.Name == A + "tbl"))
            {
                if (element.Name == A + "tbl")
                {
                    blocks.Add(new Table([.. element.Elements(A + "tr").Select(tr =>
                        (IReadOnlyList<Cell>)[.. tr.Elements(A + "tc").Select(tc => Cell.Of(DrawingText(tc)))])]));
                }
                else if (element.Name == P + "pic")
                {
                    var extent = element.Descendants(A + "ext").FirstOrDefault(e => e.Attribute("cx") is not null);
                    if (Image(zip, pictures, (string?)element.Descendants(A + "blip").FirstOrDefault()?.Attribute(R + "embed"), extent) is { } picture)
                        blocks.Add(picture);
                }
                else
                {
                    var kind = (string?)element.Descendants(P + "ph").FirstOrDefault()?.Attribute("type");
                    var title = kind is "title" or "ctrTitle";
                    foreach (var p in element.Descendants(A + "p"))
                    {
                        var runs = p.Elements(A + "r").Select(r => new Run(r.Element(A + "t")?.Value ?? "",
                            (string?)r.Element(A + "rPr")?.Attribute("b") == "1", (string?)r.Element(A + "rPr")?.Attribute("i") == "1")).ToList();
                        if (runs.All(r => string.IsNullOrWhiteSpace(r.Text))) continue;
                        blocks.Add(new Paragraph(runs, title ? 1 : 0, Bullet: !title && p.Element(A + "pPr")?.Element(A + "buNone") is null && kind is "body" or null && element.Descendants(P + "ph").Any()));
                    }
                }
            }
        }

        return blocks.Take(MaxBlocks).ToList();
    });

    private static IEnumerable<Block> WordBlocks(ZipArchive zip, XElement parent, Dictionary<string, string> links)
    {
        foreach (var element in parent.Elements())
        {
            if (element.Name == W + "p")
            {
                var properties = element.Element(W + "pPr");
                var style = (string?)properties?.Element(W + "pStyle")?.Attribute(W + "val") ?? "";
                var level = style == "Title" ? 1
                    : style.StartsWith("Heading", StringComparison.OrdinalIgnoreCase) && int.TryParse(style.AsSpan(7), out var n) ? Math.Clamp(n, 1, 3) : 0;
                var runs = new List<Run>();
                var pictures = new List<Block>();
                var broken = false;

                foreach (var run in element.Descendants(W + "r"))
                {
                    var format = run.Element(W + "rPr");
                    var text = "";
                    foreach (var part in run.Elements())
                    {
                        if (part.Name == W + "t") text += part.Value;
                        else if (part.Name == W + "tab") text += "    ";
                        else if (part.Name == W + "br" && (string?)part.Attribute(W + "type") == "page") broken = true;
                        else if (part.Name == W + "br") text += "\n";
                        else if (part.Name == W + "drawing" &&
                                 Image(zip, links, (string?)part.Descendants(A + "blip").FirstOrDefault()?.Attribute(R + "embed"),
                                     part.Descendants(Wp + "extent").FirstOrDefault()) is { } picture)
                            pictures.Add(picture);
                    }

                    if (text.Length > 0) runs.Add(new Run(text, On(format, "b"), On(format, "i"), On(format, "u")));
                }

                foreach (var picture in pictures) yield return picture;
                if (runs.Count > 0 || pictures.Count == 0)
                    yield return new Paragraph(runs, level, properties?.Element(W + "numPr") is not null,
                        (string?)properties?.Element(W + "jc")?.Attribute(W + "val") == "center");
                if (broken) yield return new PageBreak();
            }
            else if (element.Name == W + "tbl")
            {
                yield return new Table([.. element.Elements(W + "tr").Select(tr =>
                    (IReadOnlyList<Cell>)[.. tr.Elements(W + "tc").Select(tc => new Cell([.. WordBlocks(zip, tc, links)]))])]);
            }
            else if (element.Name == W + "sdt" && element.Element(W + "sdtContent") is { } content)
            {
                foreach (var block in WordBlocks(zip, content, links)) yield return block;
            }
        }
    }

    private static bool On(XElement? format, string name) =>
        format?.Element(W + name) is { } flag && (string?)flag.Attribute(W + "val") is not ("0" or "false" or "none");

    private static string DrawingText(XElement element) =>
        string.Join(" ", element.Descendants(A + "p").Select(p => string.Concat(p.Descendants(A + "t").Select(t => t.Value)))).Trim();

    private static Picture? Image(ZipArchive zip, Dictionary<string, string> links, string? id, XElement? extent)
    {
        if (id is null || !links.TryGetValue(id, out var path) || zip.GetEntry(path) is not { } entry || entry.Length > MaxPartBytes) return null;
        var type = Path.GetExtension(path).ToLowerInvariant() switch { ".png" => "image/png", ".jpg" or ".jpeg" => "image/jpeg", ".gif" => "image/gif", _ => null };
        if (type is null) return null;

        using var stream = entry.Open();
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        // 9525 drawing units make one screen pixel.
        static int Pixels(XAttribute? a) => long.TryParse(a?.Value, out var v) ? (int)Math.Clamp(v / 9525, 1, 4000) : 320;
        return new Picture(buffer.ToArray(), type, Pixels(extent?.Attribute("cx")), Pixels(extent?.Attribute("cy")));
    }

    private static HashSet<int> DateStyles(ZipArchive zip)
    {
        if (zip.GetEntry("xl/styles.xml") is null) return [];
        var root = Xml(zip, "xl/styles.xml").Root!;
        var custom = root.Descendants(S + "numFmt")
            .Where(f => ((string?)f.Attribute("formatCode") ?? "").IndexOfAny(['y', 'd']) >= 0)
            .Select(f => (int)f.Attribute("numFmtId")!).ToHashSet();
        return root.Element(S + "cellXfs")?.Elements(S + "xf")
            .Select((xf, index) => (index, id: (int?)xf.Attribute("numFmtId") ?? 0))
            .Where(x => x.id is >= 14 and <= 22 || custom.Contains(x.id))
            .Select(x => x.index).ToHashSet() ?? [];
    }

    private static string CellText(XElement cell, List<string> shared, HashSet<int> dates)
    {
        var type = (string?)cell.Attribute("t");
        if (type == "inlineStr") return string.Concat(cell.Descendants(S + "t").Select(t => t.Value));
        var value = cell.Element(S + "v")?.Value ?? "";
        if (type == "s") return int.TryParse(value, out var i) && i >= 0 && i < shared.Count ? shared[i] : "";
        if (type == "b") return value == "1" ? "TRUE" : "FALSE";
        if (type is null or "n" && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
        {
            if (dates.Contains((int?)cell.Attribute("s") ?? 0) && number is > 0 and < 2_900_000)
                return DateTime.FromOADate(number).ToString(number % 1 == 0 ? "yyyy-MM-dd" : "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            return number.ToString("0.##########", CultureInfo.InvariantCulture);
        }

        return value;
    }

    private static int? Column(string? reference)
    {
        var column = 0;
        foreach (var c in reference ?? "")
        {
            if (c is < 'A' or > 'Z' || column > 20_000) break;
            column = column * 26 + (c - 'A' + 1);
        }

        return column == 0 ? null : column - 1;
    }

    /// <summary>Relationship id to the full path of the part it points at.</summary>
    private static Dictionary<string, string> Links(ZipArchive zip, string part)
    {
        var folder = part[..part.LastIndexOf('/')];
        var rels = $"{folder}/_rels/{part[(folder.Length + 1)..]}.rels";
        if (zip.GetEntry(rels) is null) return [];
        return Xml(zip, rels).Root!.Elements()
            .Where(e => (string?)e.Attribute("TargetMode") != "External")
            .ToDictionary(e => (string)e.Attribute("Id")!, e =>
            {
                var target = (string)e.Attribute("Target")!;
                if (target.StartsWith('/')) return target.TrimStart('/');
                var pieces = folder.Split('/').ToList();
                foreach (var piece in target.Split('/'))
                {
                    if (piece == "..") { if (pieces.Count > 0) pieces.RemoveAt(pieces.Count - 1); }
                    else if (piece != ".") pieces.Add(piece);
                }

                return string.Join('/', pieces);
            });
    }

    private static XDocument Xml(ZipArchive zip, string path)
    {
        var entry = zip.GetEntry(path) ?? throw Unreadable();
        if (entry.Length > MaxPartBytes) throw new OfficeException("That file is too large to convert.");
        using var stream = entry.Open();
        return XDocument.Load(stream);
    }

    private static OfficeException Unreadable() =>
        new("That file could not be read. Use a .docx, .xlsx or .pptx file without a password.");

    private static IReadOnlyList<Block> Read(byte[] file, Func<ZipArchive, IReadOnlyList<Block>> read)
    {
        try
        {
            using var zip = new ZipArchive(new MemoryStream(file, writable: false), ZipArchiveMode.Read);
            var blocks = read(zip);
            return blocks.Count > 0 ? blocks : throw new OfficeException("That file has nothing to show.");
        }
        catch (Exception ex) when (ex is not (OfficeException or OutOfMemoryException))
        {
            throw Unreadable();
        }
    }
}
