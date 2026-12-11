using System.Net;

namespace Wireless_Battery_Monitor_Widget.Tests.Fakes;

/// <summary>An HTTP handler that answers with what the test queued, and records every request.</summary>
internal sealed class FakeHttpHandler : HttpMessageHandler
{
    private readonly Queue<Func<HttpRequestMessage, HttpResponseMessage>> _answers = new();

    public List<HttpRequestMessage> Requests { get; } = [];

    public void Respond(HttpStatusCode status, string? body = null, string? etag = null) =>
        _answers.Enqueue(_ =>
        {
            var response = new HttpResponseMessage(status);
            if (body is not null) response.Content = new StringContent(body);
            if (etag is not null) response.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue(etag);
            return response;
        });

    public void Respond(HttpStatusCode status, byte[] body) =>
        _answers.Enqueue(_ => new HttpResponseMessage(status) { Content = new ByteArrayContent(body) });

    public void Throw(Exception exception) => _answers.Enqueue(_ => throw exception);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        if (!_answers.TryDequeue(out var answer))
            throw new InvalidOperationException($"Unexpected request {request.Method} {request.RequestUri}");
        return Task.FromResult(answer(request));
    }
}
