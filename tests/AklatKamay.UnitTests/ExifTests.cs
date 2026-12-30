using AklatKamay.Shared.Pdf;
using AklatKamay.Api.Services;

namespace AklatKamay.UnitTests;

public class ExifTests
{
    [Theory]
    [InlineData(1, 0)]
    [InlineData(3, 180)]
    [InlineData(6, 90)]
    [InlineData(8, 270)]
    public void Reads_camera_orientation(byte orientation, int degrees)
    {
        byte[] jpeg =
        [
            0xFF, 0xD8, 0xFF, 0xE1, 0x00, 0x22,
            (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0,
            (byte)'M', (byte)'M', 0, 0x2A, 0, 0, 0, 8,
            0, 1,
            0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, orientation, 0, 0,
            0, 0, 0, 0,
            0xFF, 0xD9
        ];

        Assert.Equal(degrees, PdfService.JpegRotation(jpeg));
    }

    [Fact]
    public void Ignores_truncated_or_non_jpeg_data()
    {
        Assert.Equal(0, PdfService.JpegRotation([0xFF, 0xD8, 0xFF, 0xE1, 0xFF, 0xFF]));
        Assert.Equal(0, PdfService.JpegRotation([1, 2, 3]));
    }
}
