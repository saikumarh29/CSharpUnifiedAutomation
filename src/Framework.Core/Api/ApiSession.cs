using System.Text;
using Framework.Core.Browser;
using Framework.Core.Config;
using Framework.Core.Model;

namespace Framework.Core.Api;

/// <summary>One API scenario: its calls are recorded and attached to the report as "API calls" (request + response).</summary>
public sealed class ApiSession : IScenarioSession
{
    private readonly string _artifactDir;

    public ApiSession(FrameworkSettings settings, string scenarioName)
    {
        _artifactDir = PathResolver.NewArtifactDir(settings, scenarioName);
        Actions = new ApiActions(settings, this);
    }

    public ApiActions Actions { get; }
    public string Platform => "api";
    public List<Artifact> Artifacts { get; } = new();
    public List<ApiCall> Calls { get; } = new();

    public Task<Artifact?> CaptureScreenshotAsync(string label) => Task.FromResult<Artifact?>(null);

    /// <summary>Writes every request and response of the scenario to api-calls.txt (always: it is the API's "screenshot").</summary>
    public Task FinishAsync(bool failed)
    {
        if (Calls.Count == 0) return Task.CompletedTask;
        Directory.CreateDirectory(_artifactDir);
        var path = Path.Combine(_artifactDir, "api-calls.txt");
        var text = new StringBuilder();
        foreach (var (call, i) in Calls.Select((c, i) => (c, i + 1)))
        {
            text.AppendLine($"#{i} {call.Method} {call.Url}");
            foreach (var (k, v) in call.RequestHeaders) text.AppendLine($"{k}: {v}");
            if (call.RequestBody is not null) text.AppendLine().AppendLine(call.RequestBody);
            text.AppendLine($"--> {call.StatusCode} in {call.DurationMs:0} ms");
            text.AppendLine(call.ResponseBody).AppendLine(new string('─', 80));
        }
        File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
        Artifacts.Add(new Artifact($"API calls ({Calls.Count})", path, "text/plain"));
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

public sealed record ApiCall(
    string Method, string Url, IReadOnlyDictionary<string, string> RequestHeaders, string? RequestBody,
    int StatusCode, double DurationMs, string ResponseBody);
