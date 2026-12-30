using System.IO.Compression;
using AklatKamay.Client.Pages;
using AklatKamay.Shared.Images;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;

namespace AklatKamay.Client.Tests;

public class ImageStudioTests : StudioTest
{
    private IRenderedComponent<ImageStudio> Open(string tool, params string[] names)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo($"images?tool={tool}");
        var cut = Render<ImageStudio>();
        cut.FindComponent<InputFile>().UploadFiles(names.Select(n => InputFileContent.CreateFromBinary(new byte[100], n)).ToArray());
        cut.WaitForAssertion(() => Assert.False(cut.Find("#run").HasAttribute("disabled")));
        return cut;
    }

    [Fact]
    public void Resizing_keeps_the_shape_and_downloads_one_file()
    {
        var cut = Open("resize", "photo.jpg");
        cut.Find("#width").Change("100");

        cut.Find("#run").Click();

        cut.WaitForAssertion(() => Assert.Equal("photo-resized.jpg", Assert.Single(Browser.Saved).Name));
        Assert.Equal((100, 50), (Browser.Edits[0].Width, Browser.Edits[0].Height));
    }

    [Fact]
    public void Several_pictures_arrive_in_one_zip_with_unique_names()
    {
        var cut = Open("convert", "a.png", "a.webp");

        cut.Find("#run").Click();

        cut.WaitForAssertion(() => Assert.Single(Browser.Saved));
        using var zip = new ZipArchive(new MemoryStream(Browser.Saved[0].Content));
        Assert.Equal(["a.jpg", "a-2.jpg"], zip.Entries.Select(e => e.Name));
    }

    [Fact]
    public void Compressing_never_returns_a_bigger_file()
    {
        Browser.OutputSize = 500;
        var cut = Open("shrink", "tiny.png");

        cut.Find("#run").Click();

        cut.WaitForAssertion(() => Assert.Contains("original was kept", cut.Markup));
        Assert.Equal(100, Browser.Saved[0].Content.Length);
        Assert.Equal("tiny-compressed.png", Browser.Saved[0].Name);
    }

    [Fact]
    public void A_square_crop_is_centred()
    {
        var cut = Open("crop", "wide.png");
        cut.Find("#shape").Change("1");

        cut.Find("#run").Click();

        cut.WaitForAssertion(() => Assert.Single(Browser.Edits));
        var edit = Browser.Edits[0];
        Assert.Equal((100, 0, 200, 200), (edit.CropX, edit.CropY, edit.CropWidth, edit.CropHeight));
    }

    [Fact]
    public void A_crop_outside_the_picture_is_refused()
    {
        var cut = Open("crop", "wide.png");
        cut.Find("#crop-width").Change("900");

        cut.Find("#run").Click();

        cut.WaitForAssertion(() => Assert.Contains("inside the picture", cut.Find("[role=alert]").TextContent));
        Assert.Empty(Browser.Saved);
    }
}
