using System.Text;

namespace AklatKamay.Shared.Office;

public static class DocxWriter
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";

    // A4 with 2 cm margins, in twentieths of a point.
    private const int TextWidth = 9638;

    public static byte[] Create(IReadOnlyList<Block> blocks)
    {
        var pictures = new List<Picture>();
        var body = new StringBuilder();
        foreach (var block in blocks) Write(body, block, pictures, TextWidth);

        return OfficeZip.Create((xml, binary) =>
        {
            const string ml = "application/vnd.openxmlformats-officedocument.wordprocessingml";
            xml("[Content_Types].xml", OfficeZip.Types(
                [("/word/document.xml", $"{ml}.document.main+xml"), ("/word/styles.xml", $"{ml}.styles+xml"), ("/word/numbering.xml", $"{ml}.numbering+xml")]));
            xml("_rels/.rels", OfficeZip.Rels([("rId1", "officeDocument", "word/document.xml")]));
            xml("word/_rels/document.xml.rels", OfficeZip.Rels(
            [
                ("rId1", "styles", "styles.xml"), ("rId2", "numbering", "numbering.xml"),
                .. pictures.Select((p, i) => ($"rIdImg{i}", "image", $"media/image{i}.{Extension(p)}"))
            ]));
            for (var i = 0; i < pictures.Count; i++) binary($"word/media/image{i}.{Extension(pictures[i])}", pictures[i].Content);
            xml("word/styles.xml", Styles);
            xml("word/numbering.xml", Numbering);
            xml("word/document.xml",
                "<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\" " +
                "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" " +
                "xmlns:wp=\"http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing\" " +
                "xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" " +
                "xmlns:pic=\"http://schemas.openxmlformats.org/drawingml/2006/picture\"><w:body>" + body +
                "<w:sectPr><w:pgSz w:w=\"11906\" w:h=\"16838\"/><w:pgMar w:top=\"1134\" w:right=\"1134\" w:bottom=\"1134\" w:left=\"1134\"/></w:sectPr>" +
                "</w:body></w:document>");
        });
    }

    private static string Extension(Picture p) => p.ContentType == "image/png" ? "png" : "jpg";

    private static void Write(StringBuilder xml, Block block, List<Picture> pictures, int width)
    {
        switch (block)
        {
            case Paragraph p:
                xml.Append("<w:p><w:pPr>");
                if (p.Level > 0) xml.Append($"<w:pStyle w:val=\"Heading{Math.Min(p.Level, 3)}\"/>");
                if (p.Bullet) xml.Append("<w:numPr><w:ilvl w:val=\"0\"/><w:numId w:val=\"1\"/></w:numPr>");
                if (p.Centered) xml.Append("<w:jc w:val=\"center\"/>");
                xml.Append("</w:pPr>");
                foreach (var run in p.Runs)
                {
                    xml.Append("<w:r><w:rPr>").Append(run.Bold ? "<w:b/>" : "").Append(run.Italic ? "<w:i/>" : "")
                        .Append(run.Underline ? "<w:u w:val=\"single\"/>" : "").Append("</w:rPr>");
                    var lines = run.Text.Split('\n');
                    for (var i = 0; i < lines.Length; i++)
                        xml.Append(i > 0 ? "<w:br/>" : "").Append("<w:t xml:space=\"preserve\">").Append(OfficeZip.Escape(lines[i])).Append("</w:t>");
                    xml.Append("</w:r>");
                }

                xml.Append("</w:p>");
                break;

            case Picture picture:
                var shrink = Math.Min(1.0, width / 15.0 / picture.Width);
                long cx = (long)(picture.Width * shrink * 9525), cy = (long)(picture.Height * shrink * 9525);
                var n = pictures.Count;
                pictures.Add(picture);
                xml.Append($"<w:p><w:r><w:drawing><wp:inline><wp:extent cx=\"{cx}\" cy=\"{cy}\"/><wp:docPr id=\"{n + 1}\" name=\"Picture {n + 1}\"/>" +
                    "<a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/picture\"><pic:pic>" +
                    $"<pic:nvPicPr><pic:cNvPr id=\"{n + 1}\" name=\"image{n}\"/><pic:cNvPicPr/></pic:nvPicPr>" +
                    $"<pic:blipFill><a:blip r:embed=\"rIdImg{n}\"/><a:stretch><a:fillRect/></a:stretch></pic:blipFill>" +
                    $"<pic:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"{cx}\" cy=\"{cy}\"/></a:xfrm><a:prstGeom prst=\"{(picture.Round ? "ellipse" : "rect")}\"><a:avLst/></a:prstGeom></pic:spPr>" +
                    "</pic:pic></a:graphicData></a:graphic></wp:inline></w:drawing></w:r></w:p>");
                break;

            case Table table:
                var columns = table.Rows.Count == 0 ? 0 : table.Rows.Max(r => r.Count);
                if (columns == 0) break;
                var shares = table.Widths?.Count == columns ? table.Widths : [.. Enumerable.Repeat(1, columns)];
                var widths = shares.Select(s => width * s / shares.Sum()).ToArray();
                var edge = table.Borders ? "single" : "nil";
                xml.Append("<w:tbl><w:tblPr><w:tblW w:w=\"5000\" w:type=\"pct\"/><w:tblBorders>");
                foreach (var side in new[] { "top", "left", "bottom", "right", "insideH", "insideV" })
                    xml.Append($"<w:{side} w:val=\"{edge}\" w:sz=\"4\" w:color=\"999999\"/>");
                xml.Append("</w:tblBorders></w:tblPr><w:tblGrid>");
                foreach (var w in widths) xml.Append($"<w:gridCol w:w=\"{w}\"/>");
                xml.Append("</w:tblGrid>");
                foreach (var row in table.Rows)
                {
                    xml.Append("<w:tr>");
                    for (var i = 0; i < columns; i++)
                    {
                        xml.Append($"<w:tc><w:tcPr><w:tcW w:w=\"{widths[i]}\" w:type=\"dxa\"/></w:tcPr>");
                        var inside = i < row.Count ? row[i].Blocks : [];
                        foreach (var child in inside) Write(xml, child, pictures, widths[i] - 200);
                        // A cell must end with a paragraph.
                        if (inside.Count == 0 || inside[^1] is not Paragraph) xml.Append("<w:p/>");
                        xml.Append("</w:tc>");
                    }

                    xml.Append("</w:tr>");
                }

                xml.Append("</w:tbl><w:p/>");
                break;

            case PageBreak:
                xml.Append("<w:p><w:r><w:br w:type=\"page\"/></w:r></w:p>");
                break;
        }
    }

    private static string Heading(int level, int size) =>
        $"<w:style w:type=\"paragraph\" w:styleId=\"Heading{level}\"><w:name w:val=\"heading {level}\"/><w:basedOn w:val=\"Normal\"/>" +
        $"<w:pPr><w:keepNext/><w:spacing w:before=\"200\" w:after=\"80\"/><w:outlineLvl w:val=\"{level - 1}\"/></w:pPr><w:rPr><w:b/><w:sz w:val=\"{size}\"/></w:rPr></w:style>";

    private static string Styles =>
        "<w:styles xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\">" +
        "<w:docDefaults><w:rPrDefault><w:rPr><w:rFonts w:ascii=\"Calibri\" w:hAnsi=\"Calibri\" w:cs=\"Calibri\"/><w:sz w:val=\"22\"/></w:rPr></w:rPrDefault>" +
        "<w:pPrDefault><w:pPr><w:spacing w:after=\"100\"/></w:pPr></w:pPrDefault></w:docDefaults>" +
        "<w:style w:type=\"paragraph\" w:default=\"1\" w:styleId=\"Normal\"><w:name w:val=\"Normal\"/></w:style>" +
        Heading(1, 40) + Heading(2, 28) + Heading(3, 24) + "</w:styles>";

    private const string Numbering =
        "<w:numbering xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\">" +
        "<w:abstractNum w:abstractNumId=\"0\"><w:lvl w:ilvl=\"0\"><w:start w:val=\"1\"/><w:numFmt w:val=\"bullet\"/><w:lvlText w:val=\"•\"/>" +
        "<w:pPr><w:ind w:left=\"720\" w:hanging=\"360\"/></w:pPr></w:lvl></w:abstractNum><w:num w:numId=\"1\"><w:abstractNumId w:val=\"0\"/></w:num></w:numbering>";
}
