using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Framework.Core.Config;
using Framework.Core.Logging;

namespace Framework.Core.AzureDevOps;

/// <summary>
/// Thin Azure DevOps REST client (api-version 7.1) with PAT auth and retry on throttling / transient errors.
/// Used for test plan results, bug creation and fetching test cases.
/// </summary>
public sealed class AdoClient : IDisposable
{
    private const string ApiVersion = "7.1";
    private readonly HttpClient _http;
    private readonly string _projectUrl;

    public string OrganizationUrl { get; }
    public string Project { get; }

    public AdoClient(AzureDevOpsSettings settings, HttpMessageHandler? handler = null)
    {
        if (!settings.HasConnection)
            throw new ConfigurationException("AzureDevOps:OrganizationUrl, Project and Pat are required.");

        OrganizationUrl = settings.OrganizationUrl.TrimEnd('/');
        Project = settings.Project;
        _projectUrl = $"{OrganizationUrl}/{Uri.EscapeDataString(Project)}";

        _http = handler is null ? new HttpClient() : new HttpClient(handler);
        _http.Timeout = TimeSpan.FromSeconds(60);
        var token = Convert.ToBase64String(Encoding.ASCII.GetBytes(":" + settings.Pat));
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", token);
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    /// <summary>URL of a work item in the web UI.</summary>
    public string WorkItemWebUrl(int id) => $"{_projectUrl}/_workitems/edit/{id}";

    /// <summary>REST URL of a work item, as used in relations.</summary>
    public string WorkItemApiUrl(int id) => $"{OrganizationUrl}/_apis/wit/workItems/{id}";

    public Task<JsonNode> GetAsync(string relativePath) =>
        SendAsync(HttpMethod.Get, relativePath, null);

    public Task<JsonNode> PostAsync(string relativePath, object body, string contentType = "application/json") =>
        SendAsync(HttpMethod.Post, relativePath, Json(body, contentType));

    public Task<JsonNode> PatchAsync(string relativePath, object body, string contentType = "application/json") =>
        SendAsync(HttpMethod.Patch, relativePath, Json(body, contentType));

    public Task<JsonNode> PostBytesAsync(string relativePath, byte[] bytes)
    {
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return SendAsync(HttpMethod.Post, relativePath, () => content);
    }

    private static Func<HttpContent> Json(object body, string contentType) => () =>
    {
        var json = body as string ?? JsonSerializer.Serialize(body);
        var content = new StringContent(json, Encoding.UTF8);
        content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        return content;
    };

    /// <param name="relativePath">Path under the project, e.g. "_apis/wit/workitems/1", with or without query string.</param>
    private async Task<JsonNode> SendAsync(HttpMethod method, string relativePath, Func<HttpContent>? content)
    {
        var url = BuildUrl(relativePath);
        const int maxAttempts = 3;
        for (var attempt = 1; ; attempt++)
        {
            using var request = new HttpRequestMessage(method, url);
            if (content is not null) request.Content = content();

            using var response = await _http.SendAsync(request);
            var text = await response.Content.ReadAsStringAsync();

            // A bad or expired PAT gets 203 + an HTML sign-in page, which is a 2xx: catch it before parsing.
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.NonAuthoritativeInformation)
                throw new AdoException($"ADO rejected the PAT ({(int)response.StatusCode}) for {method} {url}. Check the token and its scopes (Work Items: Read & write, Test Management: Read & write).");

            if (response.IsSuccessStatusCode)
                return string.IsNullOrWhiteSpace(text) ? new JsonObject() : JsonNode.Parse(text) ?? new JsonObject();

            var transient = response.StatusCode is HttpStatusCode.TooManyRequests or >= HttpStatusCode.InternalServerError;
            if (transient && attempt < maxAttempts)
            {
                var delay = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(2 * attempt);
                Log.Warn($"ADO {method} {url} returned {(int)response.StatusCode}; retrying in {delay.TotalSeconds:0}s");
                await Task.Delay(delay);
                continue;
            }

            throw new AdoException($"ADO {method} {url} failed with {(int)response.StatusCode}: {Truncate(text, 600)}");
        }
    }

    private string BuildUrl(string relativePath)
    {
        if (relativePath.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return relativePath;
        var url = $"{_projectUrl}/{relativePath.TrimStart('/')}";
        return url.Contains("api-version=") ? url : url + (url.Contains('?') ? "&" : "?") + "api-version=" + ApiVersion;
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max] + "…";

    public void Dispose() => _http.Dispose();
}

public sealed class AdoException(string message) : Exception(message);
