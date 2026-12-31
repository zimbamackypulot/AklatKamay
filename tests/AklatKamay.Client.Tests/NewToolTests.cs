using AklatKamay.Client.Pages;
using Bunit;
using Microsoft.Extensions.DependencyInjection;

namespace AklatKamay.Client.Tests;

public class NewToolTests : BunitContext
{
    private readonly FakeBrowser _browser = new();

    public NewToolTests() => Services.AddSingleton<AklatKamay.Client.Services.IBrowser>(_browser);

    [Fact]
    public void Resume_preview_follows_the_form_and_saves_a_draft_and_a_Word_file()
    {
        var page = Render<ResumeBuilder>();

        page.Find("#name").Input("Ana Cruz");

        Assert.Contains("Ana Cruz", page.Find(".print-area").TextContent);
        Assert.Contains("Ana Cruz", _browser.Drafts.Values.Single());

        page.Find("#save-word").Click();
        Assert.Equal("Ana Cruz resume.docx", _browser.Saved.Single().Name);

        page.Find("#save-pdf").Click();
        Assert.Equal(1, _browser.Prints);
    }

    [Fact]
    public void Rename_page_offers_the_seven_conversions_and_organize_pages()
    {
        Assert.Equal(7, Render<ConvertFiles>().FindAll("[role=tab]").Count);
        Assert.NotEmpty(Render<Organize>().FindAll("input[type=file]"));
        Assert.True(Render<Rename>().Find("#run").HasAttribute("disabled"));
    }
}
