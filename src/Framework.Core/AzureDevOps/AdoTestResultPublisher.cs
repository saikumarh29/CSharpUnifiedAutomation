using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Framework.Core.Config;
using Framework.Core.Logging;
using Framework.Core.Model;

namespace Framework.Core.AzureDevOps;

/// <summary>
/// Publishes scenario outcomes to the ADO test plan. Scenarios are matched to test cases by their @TC_12345 tag;
/// the test point is found automatically in whatever suite of the plan holds the test case (no suite id needed).
/// Thread-safe: one instance is shared by all parallel workers.
/// </summary>
public sealed class AdoTestResultPublisher
{
    private readonly AdoClient _client;
    private readonly AzureDevOpsSettings _settings;
    private readonly string _environment;
    private readonly ConcurrentDictionary<int, Lazy<Task<IReadOnlyList<TestPointRef>>>> _points = new();
    private readonly SemaphoreSlim _runGate = new(1, 1);
    private Lazy<Task<IReadOnlyList<int>>>? _allSuites;
    private int? _runId;

    public AdoTestResultPublisher(AdoClient client, AzureDevOpsSettings settings, string environment)
    {
        _client = client;
        _settings = settings;
        _environment = environment;
    }

    public int? RunId => _runId;

    public async Task PublishAsync(ScenarioOutcome outcome, string? note = null)
    {
        if (outcome.TestCaseId is not { } testCaseId) return;

        var points = await FindPointsAsync(testCaseId);
        if (points.Count == 0)
        {
            Log.Warn($"ADO: test case {testCaseId} is not in test plan {_settings.TestPlanId}; outcome not published.");
            return;
        }

        if (_settings.ResultMode == AdoResultMode.TestPoint)
        {
            foreach (var point in points)
            {
                await _client.PatchAsync(
                    $"_apis/test/Plans/{_settings.TestPlanId}/Suites/{point.SuiteId}/points/{point.PointId}",
                    new { outcome = AdoOutcome(outcome.Status) });
            }
            Log.Info($"ADO: test case {testCaseId} marked {AdoOutcome(outcome.Status)} ({points.Count} point(s)).");
            return;
        }

        var runId = await EnsureRunAsync();
        var completed = outcome.StartTime.AddMilliseconds(outcome.DurationMs);
        var results = points.Select(p => new
        {
            testPoint = new { id = p.PointId.ToString() },
            testCase = new { id = testCaseId.ToString() },
            testCaseTitle = outcome.ScenarioTitle,
            automatedTestName = outcome.FullTitle,
            automatedTestStorage = outcome.FeatureFile,
            outcome = AdoOutcome(outcome.Status),
            state = "Completed",
            durationInMs = Math.Round(outcome.DurationMs),
            startedDate = outcome.StartTime.UtcDateTime.ToString("o"),
            completedDate = completed.UtcDateTime.ToString("o"),
            errorMessage = Truncate(outcome.ErrorMessage, 4000),
            stackTrace = Truncate(outcome.StackTrace, 4000),
            comment = string.Join(" ", new[] { note, outcome.Status == OutcomeStatus.Failed ? $"Failed at: {outcome.FailedStep}" : null }
                .Where(c => c is not null)) is { Length: > 0 } c ? c : null,
        }).ToArray();

        var response = await _client.PostAsync($"_apis/test/Runs/{runId}/results", results);
        var resultIds = response["value"]?.AsArray().Select(r => (int?)r?["id"]).OfType<int>().ToList() ?? new();
        Log.Info($"ADO: test case {testCaseId} → {AdoOutcome(outcome.Status)} in run {runId}.");

        // Attach the evidence (screenshots, trace) to each result.
        foreach (var resultId in resultIds)
        foreach (var artifact in outcome.Artifacts.Where(a => File.Exists(a.Path)))
        {
            try
            {
                await _client.PostAsync(
                    $"_apis/test/Runs/{runId}/Results/{resultId}/attachments?api-version=7.1-preview.1",
                    new
                    {
                        stream = Convert.ToBase64String(await File.ReadAllBytesAsync(artifact.Path)),
                        fileName = Path.GetFileName(artifact.Path),
                        comment = artifact.Name,
                        attachmentType = "GeneralAttachment",
                    });
            }
            catch (Exception ex)
            {
                Log.Warn($"ADO: attaching {Path.GetFileName(artifact.Path)} to result {resultId} failed: {ex.Message}");
            }
        }
    }

    /// <summary>Marks the ADO test run completed. Call once after the last scenario.</summary>
    public async Task CompleteRunAsync()
    {
        if (_runId is not { } runId) return;
        await _client.PatchAsync($"_apis/test/runs/{runId}", new { state = "Completed" });
        Log.Info($"ADO: test run {runId} completed: {_client.OrganizationUrl}/{_client.Project}/_testManagement/runs?runId={runId}");
    }

    private async Task<int> EnsureRunAsync()
    {
        if (_runId is { } existing) return existing;
        await _runGate.WaitAsync();
        try
        {
            if (_runId is { } created) return created;
            var name = _settings.RunName
                .Replace("{env}", _environment, StringComparison.OrdinalIgnoreCase)
                .Replace("{date}", DateTime.Now.ToString("yyyy-MM-dd HH:mm"), StringComparison.OrdinalIgnoreCase);
            var buildId = Environment.GetEnvironmentVariable("BUILD_BUILDID");
            var run = await _client.PostAsync("_apis/test/runs", new
            {
                name,
                plan = new { id = _settings.TestPlanId.ToString() },
                automated = true,
                state = "InProgress",
                startedDate = DateTime.UtcNow.ToString("o"),
                build = buildId is null ? null : new { id = buildId },
                comment = $"Environment: {_environment}",
            });
            _runId = (int?)run["id"] ?? throw new AdoException("ADO did not return a test run id.");
            Log.Info($"ADO: created test run {_runId} '{name}'.");
            return _runId.Value;
        }
        finally
        {
            _runGate.Release();
        }
    }

    private Task<IReadOnlyList<TestPointRef>> FindPointsAsync(int testCaseId) =>
        _points.GetOrAdd(testCaseId, id => new Lazy<Task<IReadOnlyList<TestPointRef>>>(() => LookupPointsAsync(id))).Value;

    private async Task<IReadOnlyList<TestPointRef>> LookupPointsAsync(int testCaseId)
    {
        // 1. One query across the project, filtered to our plan.
        try
        {
            var response = await _client.PostAsync("_apis/test/points",
                new { pointsFilter = new { testcaseIds = new[] { testCaseId } } });
            var found = response["value"]?.AsArray()
                .Where(p => (string?)p?["testPlan"]?["id"]?.ToString() == _settings.TestPlanId.ToString())
                .Select(p => new TestPointRef((int)p!["id"]!, int.Parse(p["suite"]!["id"]!.ToString())))
                .ToList();
            if (found is { Count: > 0 }) return found;
        }
        catch (Exception ex)
        {
            Log.Warn($"ADO: point query for test case {testCaseId} failed ({ex.Message}); searching the plan's suites instead.");
        }

        // 2. Fallback: walk every suite of the plan (suite list is fetched once per run).
        _allSuites ??= new Lazy<Task<IReadOnlyList<int>>>(LoadSuitesAsync);
        var points = new List<TestPointRef>();
        foreach (var suiteId in await _allSuites.Value)
        {
            var response = await _client.GetAsync(
                $"_apis/testplan/Plans/{_settings.TestPlanId}/Suites/{suiteId}/TestPoint?testCaseId={testCaseId}");
            points.AddRange(response["value"]?.AsArray()
                .Select(p => new TestPointRef((int)p!["id"]!, suiteId)) ?? Enumerable.Empty<TestPointRef>());
        }
        return points;
    }

    private async Task<IReadOnlyList<int>> LoadSuitesAsync()
    {
        var response = await _client.GetAsync($"_apis/testplan/Plans/{_settings.TestPlanId}/suites");
        return response["value"]?.AsArray().Select(s => (int)s!["id"]!).ToList() ?? new List<int>();
    }

    private static string AdoOutcome(OutcomeStatus status) => status switch
    {
        OutcomeStatus.Passed => "Passed",
        OutcomeStatus.Failed => "Failed",
        _ => "NotExecuted",
    };

    private static string? Truncate(string? s, int max) => s is null || s.Length <= max ? s : s[..max];

    private sealed record TestPointRef(int PointId, int SuiteId);
}
