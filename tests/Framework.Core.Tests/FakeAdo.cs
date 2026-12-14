using System.Collections.Concurrent;
using System.Net;
using System.Text;

namespace Framework.Core.Tests;

/// <summary>Records every request and answers from a route table: (method, url fragment) → JSON.</summary>
public sealed class FakeAdo : HttpMessageHandler
{
    private readonly List<(string Method, string UrlPart, Func<string, (HttpStatusCode, string)> Respond)> _routes = new();
    public ConcurrentQueue<(string Method, string Url, string Body, string? ContentType)> Requests { get; } = new();

    public FakeAdo On(string method, string urlPart, string json, HttpStatusCode status = HttpStatusCode.OK)
    {
        _routes.Add((method, urlPart, _ => (status, json)));
        return this;
    }

    public IEnumerable<(string Method, string Url, string Body, string? ContentType)> Calls(string method, string urlPart) =>
        Requests.Where(r => r.Method == method && r.Url.Contains(urlPart, StringComparison.OrdinalIgnoreCase));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
        var url = request.RequestUri!.ToString();
        Requests.Enqueue((request.Method.Method, url, body, request.Content?.Headers.ContentType?.MediaType));
        await Task.Delay(5, ct); // let parallel callers interleave

        // Last matching route wins, so tests can override defaults.
        var route = _routes.LastOrDefault(r => r.Method == request.Method.Method && url.Contains(r.UrlPart, StringComparison.OrdinalIgnoreCase));
        if (route.Respond is null) return new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("{\"message\":\"no route\"}") };
        var (status, json) = route.Respond(body);
        return new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }
}
