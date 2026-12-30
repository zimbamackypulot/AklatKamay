using System.Net;
using System.Text;

namespace AklatKamay.UnitTests;

internal sealed class StubHandler(HttpStatusCode status, string body) : HttpMessageHandler
{
    public int Calls { get; private set; }
    public string? LastBody { get; private set; }
    public Uri? LastUri { get; private set; }
    public HttpRequestMessage? LastRequest { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Calls++;
        LastRequest = request;
        LastUri = request.RequestUri;
        LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
}
