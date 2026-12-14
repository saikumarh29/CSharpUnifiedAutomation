using Framework.Core.Config;
using Framework.Core.Logging;
using Framework.Core.Utils;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RestAssured.Response;
using static RestAssured.Dsl;

namespace Framework.Core.Api;

/// <summary>
/// The ONE place for reusable REST actions and assertions, built on RestAssured.Net
/// (Given().When().Get().Then() style). Every API object gets it through BaseApi.Actions,
/// so API objects hold only endpoints and payloads, and steps only call API objects and these assertions.
/// Each call is recorded and attached to the report. Assertions check the LAST response.
/// </summary>
public sealed class ApiActions
{
    private static readonly HashSet<string> SecretHeaders = new(StringComparer.OrdinalIgnoreCase)
        { "Authorization", "Cookie", "X-Api-Key", "Api-Key", "Ocp-Apim-Subscription-Key" };

    private readonly FrameworkSettings _settings;
    private readonly ApiSession _session;
    private VerifiableResponse? _last;
    private string _lastBody = "";

    public ApiActions(FrameworkSettings settings, ApiSession session)
    {
        _settings = settings;
        _session = session;
    }

    /// <summary>Values saved by earlier steps of the scenario (ids created, tokens...).</summary>
    public Dictionary<string, object?> Saved { get; } = new(StringComparer.OrdinalIgnoreCase);

    // ───────────────────────────── Requests ─────────────────────────────

    public ApiActions Get(string api, string path, IDictionary<string, object>? query = null, IDictionary<string, string>? headers = null) =>
        Send(api, HttpMethod.Get, path, null, query, headers);

    public ApiActions Post(string api, string path, object body, IDictionary<string, string>? headers = null) =>
        Send(api, HttpMethod.Post, path, body, null, headers);

    public ApiActions Put(string api, string path, object body, IDictionary<string, string>? headers = null) =>
        Send(api, HttpMethod.Put, path, body, null, headers);

    public ApiActions Patch(string api, string path, object body, IDictionary<string, string>? headers = null) =>
        Send(api, HttpMethod.Patch, path, body, null, headers);

    public ApiActions Delete(string api, string path, IDictionary<string, string>? headers = null) =>
        Send(api, HttpMethod.Delete, path, null, null, headers);

    /// <summary>
    /// Sends a request to the named API (Apis:&lt;api&gt; in config): base URL, default headers and timeout come from config.
    /// </summary>
    public ApiActions Send(string api, HttpMethod method, string path, object? body = null,
        IDictionary<string, object>? query = null, IDictionary<string, string>? headers = null)
    {
        var config = _settings.Api(api);
        var url = config.BaseUrl.TrimEnd('/') + "/" + path.TrimStart('/');
        var allHeaders = new Dictionary<string, string>(config.Headers, StringComparer.OrdinalIgnoreCase);
        if (headers is not null) foreach (var (k, v) in headers) allHeaders[k] = v;

        var request = Given()
            .Timeout(TimeSpan.FromMilliseconds(config.TimeoutMs))
            .Accept("application/json");
        foreach (var (k, v) in allHeaders) request = request.Header(k, v);
        if (query is not null) foreach (var (k, v) in query) request = request.QueryParam(k, v);
        string? requestBody = null;
        if (body is not null)
        {
            requestBody = body as string ?? JsonConvert.SerializeObject(body, Formatting.Indented);
            request = request.ContentType("application/json").Body(body);
        }

        var shownUrl = query is null || query.Count == 0 ? url : $"{url}?{string.Join("&", query.Select(q => $"{q.Key}={q.Value}"))}";
        Log.Info($"{method} {shownUrl}");
        _last = request.When().Invoke(url, method);

        var extract = _last.Extract();
        _lastBody = extract.BodyAsString();
        var status = (int)extract.Response().StatusCode;
        var elapsed = extract.ResponseTime().TotalMilliseconds;
        Log.Info($"  → {status} in {elapsed:0} ms");

        _session.Calls.Add(new ApiCall(method.Method, shownUrl,
            allHeaders.ToDictionary(h => h.Key, h => SecretHeaders.Contains(h.Key) ? "******" : h.Value),
            requestBody, status, elapsed, Pretty(_lastBody)));
        return this;
    }

    // ───────────────────────────── Reading the last response ─────────────────────────────

    /// <summary>The RestAssured response, for checks not covered below: Last.Then().Header(...).</summary>
    public VerifiableResponse Last => _last ?? throw new InvalidOperationException("No API request has been sent yet in this scenario.");

    public int StatusCode => (int)Last.Extract().Response().StatusCode;

    public string Body => _lastBody;

    /// <summary>JSON value at a path ("title", "$.items[0].id", "data.user.name"); null when missing.</summary>
    public JToken? Json(string path) => Parse().SelectToken(NormalizePath(path));

    public T? Json<T>(string path) => Json(path) is { } token ? token.ToObject<T>() : default;

    public T As<T>() => JsonConvert.DeserializeObject<T>(_lastBody) ?? throw new AssertionException($"Response body is not a {typeof(T).Name}.");

    /// <summary>Saves a value from the response for later steps: Saved["postId"].</summary>
    public void Save(string name, string path) => Saved[name] = Json(path)?.ToObject<object>();

    // ───────────────────────────── Assertions (RestAssured + JSON path) ─────────────────────────────

    public void ShouldHaveStatus(int expected)
    {
        Log.Info($"Assert status {expected}");
        Last.Then().StatusCode(expected);
    }

    public void ShouldRespondWithin(int milliseconds)
    {
        Log.Info($"Assert response time < {milliseconds} ms");
        Last.Then().ResponseTime(NHamcrest.Is.LessThan(TimeSpan.FromMilliseconds(milliseconds)));
    }

    public void ShouldHaveHeader(string header, string expected)
    {
        Log.Info($"Assert header {header} = '{expected}'");
        Last.Then().Header(header, expected);
    }

    /// <summary>Validates the body against a JSON schema file (path relative to the repo or the test output folder).</summary>
    public void ShouldMatchSchema(string schemaFile)
    {
        Log.Info($"Assert body matches schema {schemaFile}");
        var path = File.Exists(schemaFile) ? schemaFile
            : File.Exists(Path.Combine(AppContext.BaseDirectory, schemaFile)) ? Path.Combine(AppContext.BaseDirectory, schemaFile)
            : PathResolver.Resolve(schemaFile);
        Last.Then().MatchesJsonSchema(File.ReadAllText(path));
    }

    /// <summary>Compares the value at a JSON path as text: 1, "1", true and "true" all match "1"/"true".</summary>
    public void ShouldHaveJson(string path, string expected)
    {
        Log.Info($"Assert {path} = '{expected}'");
        var actual = Text(Json(path));
        if (actual != expected) throw new AssertionException($"Response {path}: expected '{expected}' but was '{actual ?? "<missing>"}'.");
    }

    public void ShouldHaveJsonNotEmpty(string path)
    {
        Log.Info($"Assert {path} is not empty");
        if (string.IsNullOrWhiteSpace(Text(Json(path)))) throw new AssertionException($"Response {path} is missing or empty.");
    }

    /// <summary>Number of items of the array at the path ("$" = the body itself).</summary>
    public void ShouldHaveCount(string path, int expected)
    {
        Log.Info($"Assert {path} has {expected} item(s)");
        var count = Json(path) is JArray array ? array.Count : -1;
        if (count != expected) throw new AssertionException($"Response {path}: expected {expected} item(s) but found {(count < 0 ? "no array" : count)}.");
    }

    /// <summary>Every item of the array at arrayPath has field = expected.</summary>
    public void ShouldHaveInEveryItem(string arrayPath, string field, string expected)
    {
        Log.Info($"Assert every item of {arrayPath} has {field} = '{expected}'");
        if (Json(arrayPath) is not JArray array || array.Count == 0) throw new AssertionException($"Response {arrayPath} is not a non-empty array.");
        var wrong = array.Select((item, i) => (i, value: Text(item.SelectToken(field)))).Where(x => x.value != expected).ToList();
        if (wrong.Count > 0)
            throw new AssertionException($"{wrong.Count} of {array.Count} item(s) have {field} != '{expected}', e.g. item {wrong[0].i}: '{wrong[0].value}'.");
    }

    // ───────────────────────────── Internals ─────────────────────────────

    private JToken Parse()
    {
        try { return JToken.Parse(string.IsNullOrWhiteSpace(_lastBody) ? "null" : _lastBody); }
        catch (JsonReaderException) { throw new AssertionException($"Response body is not JSON: {Truncate(_lastBody)}"); }
    }

    private static string NormalizePath(string path) => path == "$" || path.StartsWith("$.") || path.StartsWith("$[") ? path : "$." + path;

    private static string? Text(JToken? token) => token switch
    {
        null => null,
        { Type: JTokenType.Null } => null,
        JValue { Type: JTokenType.Boolean } v => v.ToString().ToLowerInvariant(),
        JValue v => v.ToString(System.Globalization.CultureInfo.InvariantCulture),
        _ => token.ToString(Formatting.None),
    };

    private static string Pretty(string body)
    {
        try { return JToken.Parse(body).ToString(Formatting.Indented); }
        catch (JsonReaderException) { return body; }
    }

    private static string Truncate(string s) => s.Length <= 200 ? s : s[..200] + "…";
}
