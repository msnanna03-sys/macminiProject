using System.Net;
using System.Text;

namespace WeatherApi.Tests;

public record SentRequest(HttpMethod Method, Uri Uri, string? Authorization, string? Body);

/// <summary>모든 외부 HTTP 호출을 대신 받는 가짜 핸들러. 등록하지 않은 호출은 실패시켜 실제 네트워크로 나가지 않게 한다.</summary>
public class FakeHttpHandler : HttpMessageHandler
{
    private readonly Lock _lock = new();
    private readonly List<(string UrlPart, Func<HttpResponseMessage> Respond)> _routes = [];
    private readonly List<SentRequest> _requests = [];

    public IReadOnlyList<SentRequest> Requests
    {
        get { lock (_lock) return [.. _requests]; }
    }

    /// <summary>URL에 <paramref name="urlPart"/>가 들어간 요청에 응답한다. 나중에 등록한 것이 우선한다.</summary>
    public void Respond(string urlPart, string body, HttpStatusCode status = HttpStatusCode.OK, string mediaType = "application/json") =>
        AddRoute(urlPart, () => new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, mediaType) });

    public void Fail(string urlPart, HttpStatusCode status) => Respond(urlPart, "{}", status);

    /// <summary>서버에 연결하지 못한 상황을 흉내 낸다.</summary>
    public void FailConnection(string urlPart) =>
        AddRoute(urlPart, () => throw new HttpRequestException("연결 실패"));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
        var url = request.RequestUri!.AbsoluteUri;
        Func<HttpResponseMessage>? respond;
        lock (_lock)
        {
            _requests.Add(new SentRequest(request.Method, request.RequestUri, request.Headers.Authorization?.ToString(), body));
            respond = _routes.LastOrDefault(r => url.Contains(r.UrlPart)).Respond;
        }

        return respond?.Invoke() ?? throw new InvalidOperationException($"가짜 응답이 등록되지 않은 외부 호출: {url}");
    }

    private void AddRoute(string urlPart, Func<HttpResponseMessage> respond)
    {
        lock (_lock) _routes.Add((urlPart, respond));
    }
}
