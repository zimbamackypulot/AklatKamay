using System.IO.Compression;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace AklatKamay.Shared.Text;

public sealed record Slide(string Title, IReadOnlyList<string> Bullets, SlidePicture? Picture = null);

/// <summary>A JPEG shown as large as the slide allows.</summary>
public sealed record SlidePicture(byte[] Content, int Width, int Height);

/// <summary>Turns a text outline into a .pptx file without any third-party library.</summary>
public static partial class PptxWriter
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.presentationml.presentation";

    private const int MaxBullets = 6;
    private const int MaxSlideChars = 450;
    private const int MaxSlides = 100;

    [GeneratedRegex(@"^(?:#{1,6}\s+(?:slide\s*\d+\s*[:.\-–]\s*)?|slide\s*\d+\s*[:.\-–]\s*)", RegexOptions.IgnoreCase)]
    private static partial Regex TitleMarker();

    [GeneratedRegex(@"^(?:[-*•–]|\d{1,2}[.)])\s+")]
    private static partial Regex BulletMarker();

    /// <summary>"# Title" or "Slide 1: Title" starts a slide; every other line is a bullet on it.</summary>
    public static IReadOnlyList<Slide> ParseOutline(string? outline)
    {
        var slides = new List<(string Title, List<string> Bullets)>();
        foreach (var raw in (outline ?? "").Split('\n'))
        {
            var line = raw.Replace("**", "").Replace("__", "").Trim();
            if (line.Length == 0 || line is "---" or "***" || line.StartsWith("```", StringComparison.Ordinal)) continue;

            var title = TitleMarker().Match(line);
            if (title.Success || slides.Count == 0)
            {
                slides.Add((line[title.Length..].Trim(), []));
            }
            else
            {
                slides[^1].Bullets.Add(BulletMarker().Replace(line, ""));
            }
        }

        return [.. slides.SelectMany(s => Fit(s.Title, s.Bullets)).Take(MaxSlides)];
    }

    // A crowded slide continues on the next one rather than running off the page.
    private static IEnumerable<Slide> Fit(string title, List<string> bullets)
    {
        var page = new List<string>();
        var first = true;
        foreach (var bullet in bullets)
        {
            if (page.Count == MaxBullets || (page.Count > 0 && page.Sum(b => b.Length) + bullet.Length > MaxSlideChars))
            {
                yield return new Slide(first ? title : $"{title} (continued)", page);
                first = false;
                page = [];
            }

            page.Add(bullet);
        }

        yield return new Slide(first ? title : $"{title} (continued)", page);
    }

    public static byte[] Create(IReadOnlyList<Slide> slides)
    {
        if (slides.Count == 0) throw new ArgumentException("A presentation needs at least one slide.", nameof(slides));

        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Part(string name, string xml)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
                writer.Write("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
                writer.Write(xml);
            }

            var numbers = Enumerable.Range(1, slides.Count).ToList();
            const string ml = "application/vnd.openxmlformats-officedocument.presentationml";

            Part("[Content_Types].xml",
                "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
                "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
                "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
                "<Default Extension=\"jpg\" ContentType=\"image/jpeg\"/>" +
                Override("/ppt/presentation.xml", $"{ml}.presentation.main+xml") +
                Override("/ppt/slideMasters/slideMaster1.xml", $"{ml}.slideMaster+xml") +
                Override("/ppt/slideLayouts/slideLayout1.xml", $"{ml}.slideLayout+xml") +
                Override("/ppt/theme/theme1.xml", "application/vnd.openxmlformats-officedocument.theme+xml") +
                string.Concat(numbers.Select(n => Override($"/ppt/slides/slide{n}.xml", $"{ml}.slide+xml"))) +
                "</Types>");

            Part("_rels/.rels", Relationships(("rId1", "officeDocument", "ppt/presentation.xml")));

            Part("ppt/presentation.xml",
                $"<p:presentation {Namespaces}>" +
                "<p:sldMasterIdLst><p:sldMasterId id=\"2147483648\" r:id=\"rId1\"/></p:sldMasterIdLst><p:sldIdLst>" +
                string.Concat(numbers.Select(n => $"<p:sldId id=\"{255 + n}\" r:id=\"rId{n + 2}\"/>")) +
                "</p:sldIdLst><p:sldSz cx=\"12192000\" cy=\"6858000\"/><p:notesSz cx=\"6858000\" cy=\"9144000\"/></p:presentation>");

            Part("ppt/_rels/presentation.xml.rels", Relationships(
            [
                ("rId1", "slideMaster", "slideMasters/slideMaster1.xml"),
                ("rId2", "theme", "theme/theme1.xml"),
                .. numbers.Select(n => ($"rId{n + 2}", "slide", $"slides/slide{n}.xml"))
            ]));

            var placeholders = Shape(2, "title", "") + Shape(3, "body", "");
            Part("ppt/slideMasters/slideMaster1.xml",
                $"<p:sldMaster {Namespaces}><p:cSld><p:bg><p:bgPr><a:solidFill><a:schemeClr val=\"bg1\"/></a:solidFill><a:effectLst/></p:bgPr></p:bg>" +
                Tree(placeholders) + "</p:cSld>" +
                "<p:clrMap bg1=\"lt1\" tx1=\"dk1\" bg2=\"lt2\" tx2=\"dk2\" accent1=\"accent1\" accent2=\"accent2\" accent3=\"accent3\" " +
                "accent4=\"accent4\" accent5=\"accent5\" accent6=\"accent6\" hlink=\"hlink\" folHlink=\"folHlink\"/>" +
                "<p:sldLayoutIdLst><p:sldLayoutId id=\"2147483649\" r:id=\"rId1\"/></p:sldLayoutIdLst></p:sldMaster>");
            Part("ppt/slideMasters/_rels/slideMaster1.xml.rels", Relationships(
                ("rId1", "slideLayout", "../slideLayouts/slideLayout1.xml"), ("rId2", "theme", "../theme/theme1.xml")));

            Part("ppt/slideLayouts/slideLayout1.xml",
                $"<p:sldLayout {Namespaces} type=\"obj\"><p:cSld name=\"Title and Content\">{Tree(placeholders)}</p:cSld></p:sldLayout>");
            Part("ppt/slideLayouts/_rels/slideLayout1.xml.rels",
                Relationships(("rId1", "slideMaster", "../slideMasters/slideMaster1.xml")));

            Part("ppt/theme/theme1.xml", Theme);

            foreach (var n in numbers)
            {
                var slide = slides[n - 1];
                if (slide.Picture is { } picture)
                {
                    using (var media = zip.CreateEntry($"ppt/media/image{n}.jpg").Open()) media.Write(picture.Content);
                    const long slideWidth = 12192000, slideHeight = 6858000;
                    var scale = Math.Min((double)slideWidth / picture.Width, (double)slideHeight / picture.Height);
                    long cx = (long)(picture.Width * scale), cy = (long)(picture.Height * scale);
                    Part($"ppt/slides/slide{n}.xml",
                        $"<p:sld {Namespaces}><p:cSld>" + Tree(
                            $"<p:pic><p:nvPicPr><p:cNvPr id=\"2\" name=\"Page {n}\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr>" +
                            "<p:blipFill><a:blip r:embed=\"rId2\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill>" +
                            $"<p:spPr><a:xfrm><a:off x=\"{(slideWidth - cx) / 2}\" y=\"{(slideHeight - cy) / 2}\"/><a:ext cx=\"{cx}\" cy=\"{cy}\"/></a:xfrm>" +
                            "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr></p:pic>") + "</p:cSld></p:sld>");
                    Part($"ppt/slides/_rels/slide{n}.xml.rels", Relationships(
                        ("rId1", "slideLayout", "../slideLayouts/slideLayout1.xml"), ("rId2", "image", $"../media/image{n}.jpg")));
                    continue;
                }

                var title = Paragraph(slide.Title, 3200, bold: true, bullet: false);
                var body = string.Concat(slide.Bullets.Select(b => Paragraph(b, 2000, bold: false, bullet: true)));
                Part($"ppt/slides/slide{n}.xml",
                    $"<p:sld {Namespaces}><p:cSld>" +
                    Tree(Shape(2, "title", title) + (body.Length > 0 ? Shape(3, "body", body) : "")) +
                    "</p:cSld></p:sld>");
                Part($"ppt/slides/_rels/slide{n}.xml.rels",
                    Relationships(("rId1", "slideLayout", "../slideLayouts/slideLayout1.xml")));
            }
        }

        return buffer.ToArray();
    }

    private const string Namespaces =
        "xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" " +
        "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" " +
        "xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"";

    private static string Override(string part, string type) => $"<Override PartName=\"{part}\" ContentType=\"{type}\"/>";

    private static string Relationships(params (string Id, string Type, string Target)[] items) =>
        "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
        string.Concat(items.Select(i =>
            $"<Relationship Id=\"{i.Id}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/{i.Type}\" Target=\"{i.Target}\"/>")) +
        "</Relationships>";

    private static string Tree(string shapes) =>
        "<p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>" + shapes + "</p:spTree>";

    private static string Shape(int id, string kind, string paragraphs)
    {
        var isTitle = kind == "title";
        var (y, height) = isTitle ? (457200, 1143000) : (1828800, 4572000);
        var placeholder = isTitle ? "<p:ph type=\"title\"/>" : "<p:ph type=\"body\" idx=\"1\"/>";
        var text = paragraphs.Length > 0 ? paragraphs : "<a:p><a:endParaRPr lang=\"en-US\"/></a:p>";
        return $"<p:sp><p:nvSpPr><p:cNvPr id=\"{id}\" name=\"{kind}\"/><p:cNvSpPr/><p:nvPr>{placeholder}</p:nvPr></p:nvSpPr>" +
               $"<p:spPr><a:xfrm><a:off x=\"838200\" y=\"{y}\"/><a:ext cx=\"10515600\" cy=\"{height}\"/></a:xfrm>" +
               "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr>" +
               $"<p:txBody><a:bodyPr wrap=\"square\" anchor=\"{(isTitle ? "b" : "t")}\"><a:normAutofit/></a:bodyPr><a:lstStyle/>{text}</p:txBody></p:sp>";
    }

    private static string Paragraph(string text, int size, bool bold, bool bullet)
    {
        var properties = bullet
            ? "<a:pPr marL=\"342900\" indent=\"-342900\"><a:spcBef><a:spcPts val=\"1200\"/></a:spcBef><a:buClr><a:schemeClr val=\"accent1\"/></a:buClr><a:buChar char=\"•\"/></a:pPr>"
            : "<a:pPr><a:buNone/></a:pPr>";
        return $"<a:p>{properties}<a:r><a:rPr lang=\"en-US\" sz=\"{size}\" b=\"{(bold ? 1 : 0)}\" dirty=\"0\">" +
               $"<a:solidFill><a:schemeClr val=\"{(bold ? "dk2" : "tx1")}\"/></a:solidFill></a:rPr><a:t>{Escape(text)}</a:t></a:r></a:p>";
    }

    // Control characters are not allowed in XML and would make PowerPoint reject the file.
    private static string Escape(string text)
    {
        var clean = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            if (XmlConvert.IsXmlChar(text[i])) clean.Append(text[i]);
            else if (i + 1 < text.Length && XmlConvert.IsXmlSurrogatePair(text[i + 1], text[i])) clean.Append(text[i]).Append(text[++i]);
        }

        return SecurityElement.Escape(clean.ToString())!;
    }

    private static string Theme
    {
        get
        {
            static string Color(string name, string hex) => $"<a:{name}><a:srgbClr val=\"{hex}\"/></a:{name}>";
            static string Three(string item) => item + item + item;
            const string fill = "<a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill>";
            const string fonts = "<a:latin typeface=\"Calibri\"/><a:ea typeface=\"\"/><a:cs typeface=\"\"/>";

            return "<a:theme xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" name=\"Plain\"><a:themeElements>" +
                   "<a:clrScheme name=\"Plain\">" +
                   Color("dk1", "1F2937") + Color("lt1", "FFFFFF") + Color("dk2", "0B1726") + Color("lt2", "F3F4F6") +
                   Color("accent1", "0F9D8F") + Color("accent2", "D99A1C") + Color("accent3", "3B6EA8") +
                   Color("accent4", "7A5C9E") + Color("accent5", "4C8C4A") + Color("accent6", "B5523B") +
                   Color("hlink", "0B6F66") + Color("folHlink", "5B4B8A") +
                   $"</a:clrScheme><a:fontScheme name=\"Plain\"><a:majorFont>{fonts}</a:majorFont><a:minorFont>{fonts}</a:minorFont></a:fontScheme>" +
                   $"<a:fmtScheme name=\"Plain\"><a:fillStyleLst>{Three(fill)}</a:fillStyleLst>" +
                   $"<a:lnStyleLst>{Three($"<a:ln w=\"9525\">{fill}</a:ln>")}</a:lnStyleLst>" +
                   $"<a:effectStyleLst>{Three("<a:effectStyle><a:effectLst/></a:effectStyle>")}</a:effectStyleLst>" +
                   $"<a:bgFillStyleLst>{Three(fill)}</a:bgFillStyleLst></a:fmtScheme></a:themeElements></a:theme>";
        }
    }
}
