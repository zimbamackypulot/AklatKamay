using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using AklatKamay.Api.Infrastructure;
using AklatKamay.Shared.Contracts;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace AklatKamay.Api.Services;

/// <summary>
/// A picture of five digits, drawn as jittered strokes and sent as plain pixels, so there is nothing to parse.
/// It stops ordinary form-filling bots, not someone who builds a reader for it.
/// </summary>
public sealed class CaptchaService(IOptions<AppOptions> options) : IDisposable
{
    private readonly MemoryCache _answers = new(new MemoryCacheOptions { SizeLimit = 20_000 });
    private readonly MemoryCache _failures = new(new MemoryCacheOptions { SizeLimit = 20_000 });

    public bool Enabled => options.Value.Captcha;

    public (CaptchaDto Challenge, string Code) Create()
    {
        var code = RandomNumberGenerator.GetInt32(0, 100_000).ToString("D5", CultureInfo.InvariantCulture);
        var id = Guid.NewGuid().ToString("N");
        _answers.Set(id, code, new MemoryCacheEntryOptions { Size = 1, AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(3) });
        return (new CaptchaDto(id, "data:image/png;base64," + Convert.ToBase64String(Draw(code))), code);
    }

    /// <summary>Each picture can be answered once, right or wrong.</summary>
    public bool Solve(string id, string answer)
    {
        if (!Enabled) return true;
        if (!_answers.TryGetValue(id, out string? code)) return false;
        _answers.Remove(id);
        return string.Equals(code, answer.Trim(), StringComparison.Ordinal);
    }

    /// <summary>Login asks for a picture only after two wrong tries from the same address.</summary>
    public bool Suspicious(string client) => Enabled && _failures.TryGetValue(client, out int count) && count >= 2;

    public void Failed(string client) => _failures.Set(client, _failures.TryGetValue(client, out int count) ? count + 1 : 1,
        new MemoryCacheEntryOptions { Size = 1, AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(15) });

    public void Dispose()
    {
        _answers.Dispose();
        _failures.Dispose();
    }

    // Seven-segment strokes: top, top right, bottom right, bottom, bottom left, top left, middle.
    private static readonly string[] Segments = ["012345", "12", "01643", "01623", "5612", "05623", "054326", "012", "0123456", "650123"];
    private static readonly (int X1, int Y1, int X2, int Y2)[] Lines =
        [(0, 0, 20, 0), (20, 0, 20, 18), (20, 18, 20, 36), (0, 36, 20, 36), (0, 18, 0, 36), (0, 0, 0, 18), (0, 18, 20, 18)];

    private static int Random(int from, int to) => RandomNumberGenerator.GetInt32(from, to + 1);

    private const int Width = 200, Height = 64;

    private static byte[] Draw(string code)
    {
        var pixels = new byte[Width * Height];
        Array.Fill(pixels, (byte)250);

        for (var i = 0; i < code.Length; i++)
        {
            double left = 16 + i * 36 + Random(-3, 3), top = 13 + Random(-5, 5), angle = Random(-14, 14) * Math.PI / 180;
            (double, double) Place(int x, int y)
            {
                double dx = x - 10, dy = y - 18;
                return (left + 10 + dx * Math.Cos(angle) - dy * Math.Sin(angle), top + 18 + dx * Math.Sin(angle) + dy * Math.Cos(angle));
            }

            foreach (var segment in Segments[code[i] - '0'])
            {
                var (x1, y1, x2, y2) = Lines[segment - '0'];
                Curve(pixels,
                    Place(x1 + Random(-2, 2), y1 + Random(-2, 2)),
                    Place((x1 + x2) / 2 + Random(-3, 3), (y1 + y2) / 2 + Random(-3, 3)),
                    Place(x2 + Random(-2, 2), y2 + Random(-2, 2)),
                    1.8, 35);
            }
        }

        for (var i = 0; i < 6; i++)
            Curve(pixels, (Random(0, Width), Random(0, Height)), (Random(0, Width), Random(0, Height)), (Random(0, Width), Random(0, Height)), 0.8, 110);
        for (var i = 0; i < 350; i++)
            pixels[Random(0, Width * Height - 1)] = (byte)Random(60, 180);

        return Png(pixels);
    }

    private static void Curve(byte[] pixels, (double X, double Y) from, (double X, double Y) via, (double X, double Y) to, double radius, byte shade)
    {
        const int steps = 160;
        for (var step = 0; step <= steps; step++)
        {
            double t = (double)step / steps, u = 1 - t;
            double x = u * u * from.X + 2 * u * t * via.X + t * t * to.X, y = u * u * from.Y + 2 * u * t * via.Y + t * t * to.Y;
            for (var py = (int)(y - radius); py <= (int)(y + radius); py++)
            for (var px = (int)(x - radius); px <= (int)(x + radius); px++)
            {
                if (px < 0 || py < 0 || px >= Width || py >= Height) continue;
                if ((px - x) * (px - x) + (py - y) * (py - y) <= radius * radius)
                    pixels[py * Width + px] = Math.Min(pixels[py * Width + px], shade);
            }
        }
    }

    /// <summary>A minimal 8-bit grayscale PNG.</summary>
    private static byte[] Png(byte[] pixels)
    {
        using var data = new MemoryStream();
        using (var zip = new ZLibStream(data, CompressionLevel.Fastest, leaveOpen: true))
        {
            for (var row = 0; row < Height; row++)
            {
                zip.WriteByte(0); // no filter
                zip.Write(pixels, row * Width, Width);
            }
        }

        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, Width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), Height);
        header[8] = 8;

        using var file = new MemoryStream();
        file.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        Chunk(file, "IHDR", header);
        Chunk(file, "IDAT", data.ToArray());
        Chunk(file, "IEND", []);
        return file.ToArray();
    }

    private static void Chunk(Stream file, string type, byte[] body)
    {
        byte[] content = [.. Encoding.ASCII.GetBytes(type), .. body];
        var number = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, body.Length);
        file.Write(number);
        file.Write(content);

        var crc = uint.MaxValue;
        foreach (var b in content)
        {
            crc ^= b;
            for (var k = 0; k < 8; k++) crc = (crc >> 1) ^ (0xEDB88320u & (0u - (crc & 1)));
        }

        BinaryPrimitives.WriteUInt32BigEndian(number, ~crc);
        file.Write(number);
    }
}
