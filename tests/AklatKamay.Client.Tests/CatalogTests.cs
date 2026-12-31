using AklatKamay.Client.Components;
using Bunit;

namespace AklatKamay.Client.Tests;

public class CatalogTests : StudioTest
{
    [Fact]
    public void Search_and_filters_narrow_the_list()
    {
        var cut = Render<ToolCatalog>();

        cut.Find("[data-filter=pdf]").Click();
        Assert.Equal(14, cut.FindAll("a.tool").Count);

        cut.Find("#tool-search").Input("merge");
        Assert.Equal("pdf?tool=merge", Assert.Single(cut.FindAll("a.tool")).GetAttribute("href"));

        cut.Find("#tool-search").Input("zzz");
        Assert.Contains("No tool matches", cut.Markup);
    }

    [Fact]
    public void Quick_start_follows_the_kind_of_file()
    {
        var cut = Render<QuickStart>();

        cut.Find("[data-kind=Images]").Click();

        Assert.Equal("images?tool=resize", cut.FindAll(".popular a")[0].GetAttribute("href"));
    }
}
