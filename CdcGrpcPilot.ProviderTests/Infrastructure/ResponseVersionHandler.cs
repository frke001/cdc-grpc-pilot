namespace CdcGrpcPilot.ProviderTests.Infrastructure;

/// <summary>
/// TestServer can reply with HTTP/1.1; gRPC clients require the response version to match the request (HTTP/2).
/// </summary>
internal sealed class ResponseVersionHandler : DelegatingHandler
{
    public ResponseVersionHandler(HttpMessageHandler innerHandler)
        : base(innerHandler)
    {
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var response = await base.SendAsync(request, cancellationToken);
        response.Version = request.Version;
        return response;
    }
}
