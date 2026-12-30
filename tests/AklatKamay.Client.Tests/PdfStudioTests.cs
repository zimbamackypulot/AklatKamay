using AklatKamay.Client.Pages;
using AklatKamay.Shared.Common;
using AklatKamay.Shared.Contracts;
using Bunit;
using Microsoft.AspNetCore.Components.Forms;

namespace AklatKamay.Client.Tests;

public class PdfStudioTests : StudioTest
{
    private static void Upload(IRenderedComponent<PdfStudio> cut, params string[] names) =>
        cut.FindComponent<InputFile>().UploadFiles([.. names.Select(n => InputFileContent.CreateFromText("%PDF", n))]);

    [Fact]
    public void Merge_needs_two_files()
    {
        var cut = Render<PdfStudio>();

        Upload(cut, "a.pdf");
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".files li")));
        Assert.True(cut.Find("#run").HasAttribute("disabled"));

        Upload(cut, "b.pdf");
        cut.WaitForAssertion(() => Assert.False(cut.Find("#run").HasAttribute("disabled")));
    }

    [Fact]
    public void Joins_the_job_group_then_downloads_exactly_once()
    {
        var cut = Render<PdfStudio>();
        Upload(cut, "a.pdf", "b.pdf");
        cut.WaitForElement(".files");

        cut.Find("#run").Click();
        cut.WaitForAssertion(() => Assert.Single(Browser.Downloads));
        var call = Assert.Single(Api.PdfCalls);
        Hub.Push(new JobProgressDto(call.JobId, JobKind.Merge, JobStatus.Completed, 4, 4, "Completed",
            DownloadUrl: "/api/files/token", FileName: "out.pdf"));

        Assert.Equal(call.JobId, Assert.Single(Hub.Joined));
        Assert.Equal(ApiRoutes.PdfMerge, call.Route);
        Assert.Equal(("http://test/api/files/token", "out.pdf"), Assert.Single(Browser.Downloads));
        cut.WaitForAssertion(() => Assert.Contains("Completed", cut.Find(".job").TextContent));
    }

    [Fact]
    public void Clicking_page_previews_builds_the_page_range()
    {
        var cut = Render<PdfStudio>();
        cut.Find("#tool-Split").Click();
        Upload(cut, "a.pdf");
        cut.WaitForElement(".page");

        cut.FindAll(".page")[0].Click();
        cut.FindAll(".page")[1].Click();

        Assert.Equal("1-2", cut.Find("#pages").GetAttribute("value"));
        cut.Find("#run").Click();
        cut.WaitForAssertion(() => Assert.Equal("1-2", Assert.Single(Api.PdfCalls).Fields["pages"]));
    }

    [Fact]
    public void The_rotate_button_says_how_many_pages_it_will_turn()
    {
        var cut = Render<PdfStudio>();
        cut.Find("#tool-Rotate").Click();
        Upload(cut, "a.pdf");
        cut.WaitForElement(".page");
        Assert.Equal("Rotate all 3 pages", cut.Find("#run").TextContent.Trim());

        cut.FindAll(".page")[1].Click();

        Assert.Equal("Rotate 1 page", cut.Find("#run").TextContent.Trim());
    }

    [Fact]
    public void Rejects_the_wrong_file_type()
    {
        var cut = Render<PdfStudio>();

        Upload(cut, "notes.txt");

        cut.WaitForAssertion(() => Assert.Contains("Only .pdf", cut.Find("[role=alert]").TextContent));
        Assert.Empty(cut.FindAll(".files li"));
    }
}
