using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Framework.Core.Config;
using Framework.Core.Logging;
using Framework.Core.Model;

namespace Framework.Core.Reporting;

/// <summary>
/// Collects scenario outcomes (thread-safe) and writes a reporting-labs report.json + run history.
/// The HTML is rendered by reporting-labs itself ("npx reporting-labs merge").
/// </summary>
public sealed class ReportingLabsWriter
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly FrameworkSettings _settings;
    private readonly DateTimeOffset _start = DateTimeOffset.Now;
    private int _workers;

    public ReportingLabsWriter(FrameworkSettings settings) => _settings = settings;

    /// <summary>
    /// Writes report.json and history, then renders index.html. Returns the HTML path (or null).
    /// One test per scenario; every attempt is a result (retry tabs in the report). Passed-on-retry = flaky.
    /// </summary>
    public string? Finish(IReadOnlyList<ScenarioGroup> groups, IEnumerable<(string Key, string Value)>? extraEnv = null)
    {
        _workers = groups.SelectMany(g => g.Attempts).Select(o => o.WorkerIndex).Distinct().Count();
        var rs = _settings.Reporting;
        var dataDir = PathResolver.Resolve(rs.DataDir);
        var outDir = PathResolver.Resolve(rs.OutputDir);
        if (Directory.Exists(dataDir)) Directory.Delete(dataDir, recursive: true);
        Directory.CreateDirectory(Path.Combine(dataDir, "assets"));

        var tests = groups.Select(g => ToTest(g, dataDir)).ToList();
        var stats = new Dictionary<string, int>
        {
            ["passed"] = tests.Count(t => t.Outcome == "passed"),
            ["failed"] = tests.Count(t => t.Outcome == "failed"),
            ["skipped"] = tests.Count(t => t.Outcome == "skipped"),
            ["flaky"] = tests.Count(t => t.Outcome == "flaky"),
            ["timedOut"] = 0, ["interrupted"] = 0,
            ["total"] = tests.Count,
        };
        var duration = (DateTimeOffset.Now - _start).TotalMilliseconds;
        var envName = _settings.Environment.ToUpperInvariant();
        var build = Environment.GetEnvironmentVariable("BUILD_BUILDNUMBER");

        var report = new RlReport
        {
            Title = rs.Title.Replace("{env}", envName, StringComparison.OrdinalIgnoreCase),
            GeneratedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds(),
            StartTime = _start.ToUnixTimeMilliseconds(),
            Duration = duration,
            Metadata = build is null ? new() { ["env"] = envName } : new() { ["env"] = envName, ["build"] = build },
            Projects = tests.Select(t => t.Project).Distinct().OrderBy(p => p).ToList(),
            Workers = _workers,
            Stats = stats,
            Tests = tests,
            RootDir = PathResolver.RepoRoot,
            Env = BuildEnv(extraEnv),
            RunStatus = stats["failed"] > 0 ? "failed" : "passed",
            Options = BuildOptions(),
        };
        report.History = UpdateHistory(report, build);

        // No BOM: Node's JSON.parse (used by reporting-labs) rejects it.
        File.WriteAllText(Path.Combine(dataDir, "report.json"), JsonSerializer.Serialize(report, JsonOptions), new UTF8Encoding(false));
        Log.Info($"reporting-labs data written to {Path.Combine(dataDir, "report.json")} " +
                 $"({stats["passed"]} passed, {stats["flaky"]} flaky, {stats["failed"]} failed, {stats["skipped"]} skipped)");

        return rs.RenderHtml ? Render(dataDir, outDir, report.Title, stats["failed"] > 0) : null;
    }

    private RlTest ToTest(ScenarioGroup group, string dataDir)
    {
        var o = group.Final;
        var key = o.Key;
        var meta = TagParser.KeyValues(o.Tags, _settings.Reporting.EffectiveDimensions.Concat(new[] { "epic", "story", "issue", "bug", "testcase" }));
        if (o.TestCaseId is { } tc) meta["testcase"] = tc.ToString();
        foreach (var (k, v) in o.ExtraMeta) meta[k] = v;

        var outcome = group.IsFlaky ? "flaky" : StatusText(o.Status);
        var annotations = new List<RlAnnotation>();
        if (o.SkipReason is not null) annotations.Add(new RlAnnotation { Type = "skip", Description = o.SkipReason });

        return new RlTest
        {
            Id = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(key)))[..20].ToLowerInvariant(),
            Key = key,
            Title = o.ScenarioTitle,
            Path = new() { o.FeatureTitle },
            File = o.FeatureFile.Replace('\\', '/'),
            Project = o.Project,
            Tags = o.Tags.Select(t => t.StartsWith('@') ? t : "@" + t).ToList(),
            Annotations = annotations,
            Meta = meta,
            Outcome = outcome,
            ExpectedStatus = "passed",
            Duration = group.Attempts.Sum(a => a.DurationMs),
            Retries = group.Attempts.Count - 1,
            Results = group.Attempts.Select((a, i) => ToResult(a, i, dataDir)).ToList(),
        };
    }

    private RlResult ToResult(ScenarioOutcome o, int retry, string dataDir)
    {
        var result = new RlResult
        {
            Retry = retry,
            Status = StatusText(o.Status),
            Duration = o.DurationMs,
            StartTime = o.StartTime.ToUnixTimeMilliseconds(),
            WorkerIndex = o.WorkerIndex,
            Steps = o.Steps.Select(s => new RlStep
            {
                Title = s.Title, Duration = s.DurationMs, Error = s.Error, Status = s.Skipped ? "skipped" : null,
            }).ToList(),
            Attachments = o.Artifacts.Where(a => File.Exists(a.Path)).Select(a => ToAttachment(a, dataDir)).ToList(),
        };
        if (o.ErrorMessage is not null) result.Errors.Add(new RlError { Message = o.ErrorMessage, Stack = o.StackTrace });
        return result;
    }

    private static string StatusText(OutcomeStatus status) =>
        status switch { OutcomeStatus.Passed => "passed", OutcomeStatus.Failed => "failed", _ => "skipped" };

    private RlAttachment ToAttachment(Browser.Artifact a, string dataDir)
    {
        var info = new FileInfo(a.Path);
        var rs = _settings.Reporting;
        if (rs.EmbedAttachments && a.ContentType.StartsWith("image/") && info.Length <= rs.EmbedLimitBytes)
        {
            return new RlAttachment
            {
                Name = a.Name, ContentType = a.ContentType, Size = info.Length,
                Src = $"data:{a.ContentType};base64,{Convert.ToBase64String(File.ReadAllBytes(a.Path))}",
            };
        }

        // Copied next to report.json; "reporting-labs merge" copies assets/ into the final report folder.
        var name = $"{Guid.NewGuid():N}{Path.GetExtension(a.Path)}";
        File.Copy(a.Path, Path.Combine(dataDir, "assets", name));
        return new RlAttachment { Name = a.Name, ContentType = a.ContentType, Size = info.Length, Src = "assets/" + name };
    }

    private List<RlEnvRow> BuildEnv(IEnumerable<(string Key, string Value)>? extra)
    {
        var rows = new List<RlEnvRow>
        {
            new() { K = "Framework", V = "Reqnroll + Playwright .NET + NUnit" },
            new() { K = "Playwright", V = typeof(Microsoft.Playwright.IPage).Assembly.GetName().Version?.ToString(3) ?? "" },
            new() { K = ".NET", V = RuntimeInformation.FrameworkDescription },
            new() { K = "OS", V = RuntimeInformation.OSDescription },
            new() { K = "Environment", V = _settings.Environment },
            new() { K = "Base URL", V = _settings.App.BaseUrl, Href = _settings.App.BaseUrl.StartsWith("http") ? _settings.App.BaseUrl : null },
            new() { K = "Browser", V = $"{_settings.Browser.Name}{(string.IsNullOrEmpty(_settings.Browser.Channel) ? "" : $" ({_settings.Browser.Channel})")}, headless={_settings.Browser.Headless}" },
            new() { K = "Workers", V = _workers.ToString() },
            new() { K = "ADO publishing", V = _settings.AzureDevOps.Enabled ? $"on (plan {_settings.AzureDevOps.TestPlanId})" : "off" },
            new() { K = "ADO bug creation", V = _settings.AzureDevOps.BugCreationEnabled ? "on" : "off" },
        };
        var branch = Environment.GetEnvironmentVariable("BUILD_SOURCEBRANCHNAME");
        var commit = Environment.GetEnvironmentVariable("BUILD_SOURCEVERSION");
        if (branch is not null) rows.Add(new() { K = "Branch", V = branch });
        if (commit is not null) rows.Add(new() { K = "Commit", V = commit[..Math.Min(8, commit.Length)] });
        foreach (var (k, v) in extra ?? Enumerable.Empty<(string, string)>()) rows.Add(new() { K = k, V = v });
        return rows;
    }

    private RlOptions BuildOptions()
    {
        var rs = _settings.Reporting;
        var options = new RlOptions
        {
            Dimensions = rs.EffectiveDimensions.ToList(),
            Logo = ResolveLogo(rs.Logo),
        };
        if (!string.IsNullOrEmpty(rs.ProjectName) || !string.IsNullOrEmpty(rs.Team))
        {
            options.Project = new();
            if (!string.IsNullOrEmpty(rs.ProjectName)) options.Project["name"] = rs.ProjectName;
            if (!string.IsNullOrEmpty(rs.Team)) options.Project["team"] = rs.Team;
        }

        var ado = _settings.AzureDevOps;
        if (!string.IsNullOrEmpty(ado.OrganizationUrl) && !string.IsNullOrEmpty(ado.Project))
        {
            var workItem = $"{ado.OrganizationUrl.TrimEnd('/')}/{Uri.EscapeDataString(ado.Project)}/_workitems/edit/{{id}}";
            options.Links["testcase"] = workItem;
            options.Links["bug"] = workItem;
        }
        return options;
    }

    private static string? ResolveLogo(string logo)
    {
        if (string.IsNullOrWhiteSpace(logo)) return null;
        if (logo.StartsWith("http") || logo.StartsWith("data:")) return logo;
        var path = PathResolver.Resolve(logo);
        if (!File.Exists(path)) { Log.Warn($"Report logo not found: {path}"); return null; }
        var type = Path.GetExtension(path).ToLowerInvariant() == ".svg" ? "image/svg+xml" : "image/png";
        return $"data:{type};base64,{Convert.ToBase64String(File.ReadAllBytes(path))}";
    }

    private List<RlHistoryEntry> UpdateHistory(RlReport report, string? build)
    {
        var file = PathResolver.Resolve(_settings.Reporting.HistoryFile);
        var history = new List<RlHistoryEntry>();
        try
        {
            if (File.Exists(file))
                history = JsonSerializer.Deserialize<List<RlHistoryEntry>>(File.ReadAllText(file), JsonOptions) ?? new();
        }
        catch (Exception ex)
        {
            Log.Warn($"Ignoring unreadable report history {file}: {ex.Message}");
        }

        history.Add(new RlHistoryEntry
        {
            Time = report.StartTime,
            Duration = report.Duration,
            Passed = report.Stats["passed"],
            Failed = report.Stats["failed"],
            Skipped = report.Stats["skipped"],
            Flaky = report.Stats["flaky"],
            Total = report.Stats["total"],
            Label = build,
            Tests = report.Tests.ToDictionary(t => t.Key, t => new object[] { HistoryCode(t.Outcome), Math.Round(t.Results.LastOrDefault()?.Duration ?? t.Duration) }),
        });
        history = history.TakeLast(Math.Max(1, _settings.Reporting.HistoryKeep)).ToList();
        File.WriteAllText(file, JsonSerializer.Serialize(history, JsonOptions));
        return history;
    }

    /// <summary>History codes used by reporting-labs: p passed, f failed, k flaky, s skipped.</summary>
    private static string HistoryCode(string outcome) =>
        outcome switch { "passed" => "p", "flaky" => "k", "skipped" => "s", _ => "f" };

    /// <summary>Renders index.html via the reporting-labs CLI installed by "npm install" in the repository root.</summary>
    private string? Render(string dataDir, string outDir, string title, bool failed)
    {
        var root = PathResolver.RepoRoot;
        if (!File.Exists(Path.Combine(root, "node_modules", "reporting-labs", "bin", "cli.js")))
        {
            Log.Warn($"reporting-labs is not installed. Run 'npm install' in {root} once; the raw data is in {dataDir}.");
            return null;
        }

        var psi = new ProcessStartInfo("node")
        {
            WorkingDirectory = root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var arg in new[] { Path.Combine("node_modules", "reporting-labs", "bin", "cli.js"), "merge", dataDir, "-o", outDir, "--title", title })
            psi.ArgumentList.Add(arg);

        try
        {
            using var process = Process.Start(psi)!;
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(120_000)) { process.Kill(true); Log.Warn("reporting-labs render timed out."); return null; }
            if (process.ExitCode != 0)
            {
                Log.Warn($"reporting-labs render failed ({process.ExitCode}): {stderr.Result}{stdout.Result}");
                return null;
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Could not run node to render the report ({ex.Message}). Is Node.js installed and on PATH?");
            return null;
        }

        var html = Path.Combine(outDir, "index.html");
        Log.Info($"reporting-labs report: {html}");
        OpenIfAsked(html, failed);
        return html;
    }

    private void OpenIfAsked(string html, bool failed)
    {
        var open = _settings.Reporting.Open.ToLowerInvariant();
        var isCi = Environment.GetEnvironmentVariable("CI") is not null || Environment.GetEnvironmentVariable("TF_BUILD") is not null;
        if (isCi || open == "never" || (open == "on-failure" && !failed)) return;
        try { Process.Start(new ProcessStartInfo(html) { UseShellExecute = true }); } catch { /* no desktop */ }
    }
}
