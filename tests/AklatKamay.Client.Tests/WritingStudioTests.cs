using AklatKamay.Client.Components;
using AklatKamay.Client.Pages;
using AklatKamay.Shared.Common;
using AklatKamay.Shared.Contracts;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace AklatKamay.Client.Tests;

public class WritingStudioTests : StudioTest
{
    [Fact]
    public void Counts_words_as_you_type()
    {
        var cut = Render<WritingStudio>();

        cut.Find("#input").Input("One two three. Four!");

        Assert.Equal("4", cut.Find("[data-stat=words]").TextContent);
        Assert.Equal("2", cut.Find("[data-stat=sentences]").TextContent);
    }

    [Fact]
    public void Paraphrase_sends_the_mode_and_shows_a_diff()
    {
        var cut = Render<WritingStudio>();
        cut.Find("#mode").Change(nameof(ParaphraseMode.Formal));
        cut.Find("#byok").Change("my-key");
        cut.Find("#input").Input("original text");

        cut.Find("#run").Click();

        cut.WaitForAssertion(() => Assert.Equal("rewritten text", cut.Find("#output").GetAttribute("value")));
        var (request, key) = Assert.Single(Api.TextCalls);
        Assert.Equal(ParaphraseMode.Formal, ((ParaphraseRequest)request).Mode);
        Assert.Equal("my-key", key);
        Assert.NotEmpty(cut.FindAll(".diff ins"));
    }

    [Fact]
    public void Choosing_ollama_never_sends_the_cloud_key()
    {
        var cut = Render<WritingStudio>();
        cut.Find("#byok").Change("my-key");
        cut.Find("#provider").Change(nameof(ProviderKind.Ollama));
        cut.Find("#input").Input("text");

        cut.Find("#run").Click();

        cut.WaitForAssertion(() => Assert.Null(Assert.Single(Api.TextCalls).Key));
    }

    [Fact]
    public void Shows_provider_errors()
    {
        Api.TextReply = Result<TextResultDto>.Fail("No AI provider is available.", ErrorKind.ProviderUnavailable);
        var cut = Render<WritingStudio>();
        cut.Find("#input").Input("text");

        cut.Find("#run").Click();

        cut.WaitForAssertion(() => Assert.Contains("No AI provider", cut.Find("[role=alert]").TextContent));
        Assert.Contains("Failed", cut.Find(".job").TextContent);
    }

    [Fact]
    public void Grammar_lists_the_issues()
    {
        var cut = Render<WritingStudio>();
        cut.Find("#tab-Grammar").Click();
        cut.Find("#input").Input("I has a dog.");

        cut.Find("#run").Click();

        cut.WaitForAssertion(() => Assert.Contains("agreement", cut.Find(".issues").TextContent));
    }

    [Fact]
    public void Compare_tab_highlights_changes_without_calling_the_server()
    {
        var cut = Render<WritingStudio>();
        cut.Find("#tab-Compare").Click();

        cut.Find("#compare-a").Input("red apple");
        cut.Find("#compare-b").Input("green apple");
        Assert.Empty(cut.FindAll(".diff"));
        cut.Find("#compare-run").Click();

        Assert.Equal("red", cut.Find(".diff-old del").TextContent);
        Assert.Equal("green", cut.Find(".diff-new ins").TextContent);
        Assert.Empty(Api.TextCalls);
    }

    [Fact]
    public void Editing_clears_the_old_comparison_and_identical_texts_say_so()
    {
        var cut = Render<WritingStudio>();
        cut.Find("#tab-Compare").Click();
        Assert.True(cut.Find("#compare-run").HasAttribute("disabled"));

        cut.Find("#compare-a").Input("one");
        cut.Find("#compare-run").Click();
        Assert.NotEmpty(cut.FindAll(".diff"));

        cut.Find("#compare-b").Input("one");
        Assert.Empty(cut.FindAll(".diff"));
        cut.Find("#compare-run").Click();

        Assert.Contains("the same", cut.Find("[role=status]").TextContent);
    }

    [Theory]
    [InlineData("Translate", typeof(TranslateRequest))]
    [InlineData("Humanize", typeof(HumanizeRequest))]
    [InlineData("AiCheck", typeof(DetectRequest))]
    [InlineData("Create", typeof(CreateRequest))]
    public void Each_new_tool_sends_its_own_request(string tab, Type expected)
    {
        var cut = Render<WritingStudio>();
        cut.Find($"#tab-{tab}").Click();
        cut.Find("#input").Input("some text");

        cut.Find("#run").Click();

        cut.WaitForAssertion(() => Assert.IsType(expected, Assert.Single(Api.TextCalls).Request));
    }

    [Fact]
    public void A_slide_outline_can_be_saved_as_powerpoint_without_another_upload()
    {
        Api.TextReply = Result<TextResultDto>.Ok(new("# Title\n- one", ProviderKind.Gemini, false));
        var cut = Render<WritingStudio>();
        cut.Find("#tab-Create").Click();
        cut.Find("#create-type").Change(nameof(CreateType.SlideOutline));
        cut.Find("#input").Input("a talk about reading");
        cut.Find("#run").Click();

        cut.WaitForElement("#pptx").Click();

        cut.WaitForAssertion(() => Assert.Single(Browser.Saved));
        Assert.Equal("presentation.pptx", Browser.Saved[0].Name);
        Assert.Equal("PK"u8.ToArray(), Browser.Saved[0].Content[..2]);
        Assert.Single(Api.TextCalls);
    }

    [Fact]
    public void Similarity_marks_copied_phrases_without_calling_the_server()
    {
        var cut = Render<WritingStudio>();
        cut.Find("#tab-Similarity").Click();

        cut.Find("#sim-text").Input("I think the quick brown fox jumps over everything.");
        cut.Find("#sim-source").Input("The quick brown fox jumps over the lazy dog.");
        cut.Find("#sim-run").Click();

        Assert.Equal("the quick brown fox jumps over", cut.Find("mark").TextContent);
        Assert.Empty(Api.TextCalls);
    }

    [Fact]
    public void Builds_a_citation_in_the_browser()
    {
        var cut = Render<CitationForm>();
        cut.Find("#cite-authors").Change("Rizal, Jose");
        cut.Find("#cite-title").Change("Noli Me Tangere");
        cut.Find("#cite-year").Change("1887");

        cut.Find("#cite-generate").Click();

        Assert.Equal("Rizal, J. (1887). Noli Me Tangere.", cut.Find(".citation").TextContent.Trim());
        Assert.Equal("Noli Me Tangere", cut.Find(".citation em").TextContent);
    }
}

public class DeepLinkTests : StudioTest
{
    private void GoTo(string url) => Services.GetRequiredService<NavigationManager>().NavigateTo(url);

    [Fact]
    public void Home_links_open_the_requested_pdf_tool()
    {
        GoTo("pdf?tool=rotate");

        var cut = Render<PdfStudio>();

        Assert.Equal("true", cut.Find("#tool-Rotate").GetAttribute("aria-selected"));
    }

    [Theory]
    [InlineData("grammar", "#tab-Grammar")]
    [InlineData("compare", "#tab-Compare")]
    [InlineData("nonsense", "#tab-Paraphrase")]
    [InlineData("99", "#tab-Paraphrase")]
    public void Writing_links_open_the_requested_tool(string tool, string expected)
    {
        GoTo($"writing?tool={tool}");

        var cut = Render<WritingStudio>();

        Assert.Equal("true", cut.Find(expected).GetAttribute("aria-selected"));
    }

    [Fact]
    public void Every_home_entry_names_a_real_tool()
    {
        var links = Render<ToolCatalog>().FindAll("a.tool").Select(a => a.GetAttribute("href")!).ToList();

        Assert.Equal(30, links.Count);
        foreach (var link in links)
        {
            GoTo(link);
            // These pages hold one tool each, or choose it from the address, so there are no tabs to check.
            if (link.Split('?')[0] is "organize" or "rename" or "resume") continue;
            IRenderedComponent<Microsoft.AspNetCore.Components.IComponent> cut = link.Split('?')[0] switch
            {
                "pdf" => Render<PdfStudio>(),
                "images" => Render<ImageStudio>(),
                "convert" => Render<ConvertFiles>(),
                _ => Render<WritingStudio>()
            };
            var selected = cut.Find("[aria-selected=true]").Id!.Split('-')[1];
            Assert.Equal(link.Split('=')[1], selected, ignoreCase: true);
        }
    }
}
