using System.Net;
using System.Security.Cryptography;
using System.Text;
using FPVChaseAndTag.Updates;

sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responseFactory) : HttpMessageHandler
{
    public int RequestCount { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        RequestCount++;
        var response = responseFactory(request);
        response.RequestMessage = request;
        return Task.FromResult(response);
    }
}
