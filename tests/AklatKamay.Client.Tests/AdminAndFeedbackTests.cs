using System.Net;
using AklatKamay.Client.Components;
using AklatKamay.Client.Pages;
using AklatKamay.Client.Services;
using AklatKamay.Shared.Common;
using AklatKamay.Shared.Contracts;
using Bunit;

namespace AklatKamay.Client.Tests;

public class AdminLiveTests : StudioTest
{
    [Fact]
    public void A_refused_connection_shows_no_data()
    {
        AdminHub.Refuse = true;

        var cut = Render<AdminLive>();

        cut.WaitForAssertion(() => Assert.Contains("Access denied", cut.Find("[role=alert]").TextContent));
        Assert.Empty(cut.FindAll("[data-stat]"));
    }

    [Fact]
    public void Updates_live_and_shows_disconnects()
    {
        var cut = Render<AdminLive>();
        cut.WaitForAssertion(() => Assert.Equal("1", cut.Find("[data-stat=total]").TextContent));

        AdminHub.Push(FakeAdminHub.Telemetry(total: 7));
        cut.WaitForAssertion(() => Assert.Equal("7", cut.Find("[data-stat=total]").TextContent));
        Assert.Contains("abcd1234", cut.Find("table").TextContent);

        AdminHub.Drop();
        cut.WaitForAssertion(() => Assert.Contains("Disconnected", cut.Markup));
    }
}

public class FeedbackModalTests : StudioTest
{
    private IRenderedComponent<FeedbackModal> Open() => Render<FeedbackModal>(p => p.Add(m => m.Open, true));

    [Fact]
    public void Sends_the_form_and_thanks_the_user()
    {
        var cut = Open();
        cut.Find("#fb-type").Change(nameof(FeedbackType.BugReport));
        cut.Find("#fb-message").Change("The split tool crashed.");

        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.Contains("Thank you", cut.Markup));
        Assert.Equal(FeedbackType.BugReport, Assert.Single(Sender.Sent).Type);
    }

    [Fact]
    public void Keeps_the_message_when_sending_fails()
    {
        Sender.Reply = Result<bool>.Fail("The mail service is unreachable.");
        var cut = Open();
        cut.Find("#fb-message").Change("Please add dark mode.");

        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.Contains("unreachable", cut.Find("[role=alert]").TextContent));
        Assert.Equal("Please add dark mode.", cut.Find("#fb-message").GetAttribute("value"));
    }

    [Fact]
    public void Includes_a_hidden_honeypot() => Assert.Equal("-1", Open().Find("#fb-botcheck").GetAttribute("tabindex"));
}

public class FeedbackSenderTests
{
    private sealed class Handler : HttpMessageHandler
    {
        public List<Uri> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"success":true}""", System.Text.Encoding.UTF8, "application/json")
            });
        }
    }

    [Fact]
    public async Task With_a_public_key_posts_straight_to_web3forms()
    {
        var handler = new Handler();
        var sender = new FeedbackSender(new HttpClient(handler), new ClientSettings(new Uri("http://test/"), "public-key"), new FakeApi());

        var result = await sender.SendAsync(new ContactFormDto { Message = "A long enough message." });

        Assert.True(result.IsSuccess);
        Assert.Equal(Web3FormsPayload.Endpoint, Assert.Single(handler.Requests).ToString());
    }

    [Fact]
    public async Task A_filled_honeypot_sends_nothing()
    {
        var handler = new Handler();
        var sender = new FeedbackSender(new HttpClient(handler), new ClientSettings(new Uri("http://test/"), "public-key"), new FakeApi());

        await sender.SendAsync(new ContactFormDto { Message = "A long enough message.", BotCheck = "bot" });

        Assert.Empty(handler.Requests);
    }
}
