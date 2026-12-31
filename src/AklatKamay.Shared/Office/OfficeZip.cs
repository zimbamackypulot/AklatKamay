using System.IO.Compression;
using System.Security;
using System.Text;
using System.Xml;

namespace AklatKamay.Shared.Office;

/// <summary>What the Office writers have in common.</summary>
internal static class OfficeZip
{
    public const string PackageRels = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    public static byte[] Create(Action<Action<string, string>, Action<string, byte[]>> write)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Xml(string name, string xml)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
                writer.Write("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
                writer.Write(xml);
            }

            void Binary(string name, byte[] content)
            {
                using var stream = zip.CreateEntry(name).Open();
                stream.Write(content);
            }

            write(Xml, Binary);
        }

        return buffer.ToArray();
    }

    public static string Types(IEnumerable<(string Part, string Type)> overrides) =>
        "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
        "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
        "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
        "<Default Extension=\"png\" ContentType=\"image/png\"/><Default Extension=\"jpg\" ContentType=\"image/jpeg\"/>" +
        string.Concat(overrides.Select(o => $"<Override PartName=\"{o.Part}\" ContentType=\"{o.Type}\"/>")) + "</Types>";

    public static string Rels(IEnumerable<(string Id, string Type, string Target)> items) =>
        "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
        string.Concat(items.Select(i => $"<Relationship Id=\"{i.Id}\" Type=\"{PackageRels}/{i.Type}\" Target=\"{i.Target}\"/>")) +
        "</Relationships>";

    // Control characters are not allowed in XML and would make Office reject the file.
    public static string Escape(string text)
    {
        var clean = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            if (XmlConvert.IsXmlChar(text[i])) clean.Append(text[i]);
            else if (i + 1 < text.Length && XmlConvert.IsXmlSurrogatePair(text[i + 1], text[i])) clean.Append(text[i]).Append(text[++i]);
        }

        return SecurityElement.Escape(clean.ToString())!;
    }
}
