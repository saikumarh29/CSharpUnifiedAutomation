using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Framework.Core.Config;
using Framework.Core.Logging;
using Framework.Core.Model;

namespace Framework.Core.AzureDevOps;

/// <summary>
/// Files an ADO bug when a scenario fails: repro steps, error, environment, screenshot attachment and a
/// "Tested By" link to the test case. If an open bug with the same title already exists it adds a comment
/// to that bug instead, so re-runs do not flood the backlog with duplicates.
/// </summary>
public sealed class AdoBugService
{
    private static readonly string[] ClosedStates = { "Closed", "Resolved", "Done", "Removed" };
    private readonly AdoClient _client;
    private readonly BugSettings _bug;
    private readonly FrameworkSettings _settings;

    public AdoBugService(AdoClient client, FrameworkSettings settings)
    {
        _client = client;
        _settings = settings;
        _bug = settings.AzureDevOps.Bug;
    }

    /// <returns>The id of the created (or existing) bug.</returns>
    public async Task<int?> ReportFailureAsync(ScenarioOutcome outcome)
    {
        var title = Truncate($"[Automation][{_settings.Environment.ToUpperInvariant()}] {outcome.FullTitle} failed", 255);

        if (_bug.SkipIfOpenDuplicate && await FindOpenBugAsync(title) is { } existing)
        {
            await _client.PostAsync($"_apis/wit/workItems/{existing}/comments?api-version=7.1-preview.4",
                new { text = $"<p>Failed again on {DateTime.Now:yyyy-MM-dd HH:mm} ({_settings.Environment}).</p>{ErrorHtml(outcome)}" });
            Log.Info($"ADO: scenario failed again; commented on existing bug {existing}: {_client.WorkItemWebUrl(existing)}");
            return existing;
        }

        var ops = new List<object>
        {
            Add("/fields/System.Title", title),
            Add("/fields/Microsoft.VSTS.TCM.ReproSteps", ReproStepsHtml(outcome)),
            Add("/fields/Microsoft.VSTS.Common.Priority", TagParser.AdoPriority(outcome.Tags) ?? _bug.Priority),
            Add("/fields/System.Tags", _bug.Tags),
        };
        if (!string.IsNullOrWhiteSpace(_bug.Severity)) ops.Add(Add("/fields/Microsoft.VSTS.Common.Severity", _bug.Severity));
        if (!string.IsNullOrWhiteSpace(_bug.AreaPath)) ops.Add(Add("/fields/System.AreaPath", _bug.AreaPath));
        if (!string.IsNullOrWhiteSpace(_bug.IterationPath)) ops.Add(Add("/fields/System.IterationPath", _bug.IterationPath));
        if (!string.IsNullOrWhiteSpace(_bug.AssignedTo)) ops.Add(Add("/fields/System.AssignedTo", _bug.AssignedTo));
        foreach (var (field, value) in _bug.AdditionalFields) ops.Add(Add($"/fields/{field}", value));

        if (_bug.LinkToTestCase && outcome.TestCaseId is { } tcId)
            ops.Add(Add("/relations/-", new { rel = "Microsoft.VSTS.Common.TestedBy-Reverse", url = _client.WorkItemApiUrl(tcId) }));

        foreach (var artifact in outcome.Artifacts.Where(a => a.ContentType == "image/png" && File.Exists(a.Path)).TakeLast(3))
        {
            try
            {
                var upload = await _client.PostBytesAsync(
                    $"_apis/wit/attachments?fileName={Uri.EscapeDataString(Path.GetFileName(artifact.Path))}",
                    await File.ReadAllBytesAsync(artifact.Path));
                ops.Add(Add("/relations/-", new { rel = "AttachedFile", url = (string?)upload["url"], attributes = new { comment = artifact.Name } }));
            }
            catch (Exception ex)
            {
                Log.Warn($"ADO: uploading {artifact.Path} failed: {ex.Message}");
            }
        }

        var bug = await _client.PostAsync("_apis/wit/workitems/$Bug", ops, "application/json-patch+json");
        var id = (int?)bug["id"];
        Log.Info($"ADO: created bug {id}: {(id is null ? "" : _client.WorkItemWebUrl(id.Value))}");
        return id;
    }

    private async Task<int?> FindOpenBugAsync(string title)
    {
        var states = string.Join(", ", ClosedStates.Select(s => $"'{s}'"));
        var wiql = "SELECT [System.Id] FROM WorkItems WHERE [System.TeamProject] = @project " +
                   "AND [System.WorkItemType] = 'Bug' " +
                   $"AND [System.Title] = '{title.Replace("'", "''")}' AND [System.State] NOT IN ({states}) " +
                   "ORDER BY [System.CreatedDate] DESC";
        var result = await _client.PostAsync("_apis/wit/wiql", new { query = wiql });
        return result["workItems"]?.AsArray().Select(w => (int?)w?["id"]).FirstOrDefault(i => i is not null);
    }

    private string ReproStepsHtml(ScenarioOutcome o)
    {
        var html = new StringBuilder();
        html.Append("<h3>Automated scenario failed</h3>");
        html.Append("<table>");
        Row("Feature", o.FeatureTitle);
        Row("Scenario", o.ScenarioTitle);
        Row("Environment", $"{_settings.Environment} ({_settings.App.BaseUrl})");
        Row("Browser", o.Project);
        Row("Feature file", o.FeatureFile);
        Row("Tags", string.Join(" ", o.Tags));
        Row("Run", Environment.GetEnvironmentVariable("BUILD_BUILDNUMBER") ?? $"local – {Environment.MachineName}");
        Row("Time", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        html.Append("</table>");

        html.Append("<h4>Steps</h4><ol>");
        foreach (var step in o.Steps)
        {
            var mark = step.Error is not null ? " ❌" : step.Skipped ? " (not run)" : " ✔";
            html.Append("<li>").Append(WebUtility.HtmlEncode(step.Title)).Append(mark).Append("</li>");
        }
        html.Append("</ol>");
        html.Append(ErrorHtml(o));
        return html.ToString();

        void Row(string k, string v) =>
            html.Append("<tr><td><b>").Append(k).Append("</b></td><td>").Append(WebUtility.HtmlEncode(v)).Append("</td></tr>");
    }

    private static string ErrorHtml(ScenarioOutcome o) =>
        $"<h4>Error</h4><p><b>Failed step:</b> {WebUtility.HtmlEncode(o.FailedStep ?? "-")}</p>" +
        $"<pre>{WebUtility.HtmlEncode(Truncate(o.ErrorMessage ?? "", 3000))}</pre>";

    private static object Add(string path, object value) => new { op = "add", path, value };

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];
}
