using System.IO.Compression;

namespace AklatKamay.Shared.Pdf;

public static class PdfZip
{
    public static byte[] Create(IReadOnlyList<byte[]> parts)
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            for (var i = 0; i < parts.Count; i++)
            {
                using var entry = archive.CreateEntry($"part-{i + 1:D3}.pdf").Open();
                entry.Write(parts[i]);
            }
        }

        return buffer.ToArray();
    }
}
