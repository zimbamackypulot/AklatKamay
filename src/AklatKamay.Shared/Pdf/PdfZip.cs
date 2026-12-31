using System.IO.Compression;

namespace AklatKamay.Shared.Pdf;

public static class PdfZip
{
    public static byte[] Create(IReadOnlyList<byte[]> parts) =>
        Create([.. parts.Select((part, i) => ($"part-{i + 1:D3}.pdf", part))]);

    public static byte[] Create(IReadOnlyList<(string Name, byte[] Content)> files)
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in files)
            {
                using var entry = archive.CreateEntry(name).Open();
                entry.Write(content);
            }
        }

        return buffer.ToArray();
    }
}
