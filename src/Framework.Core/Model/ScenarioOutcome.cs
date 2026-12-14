using System.Text.RegularExpressions;
using Framework.Core.Browser;

namespace Framework.Core.Model;

public enum OutcomeStatus
{
    Passed,
    Failed,
    Skipped,
}

/// <summary>Everything known about one finished scenario. Filled by the hooks, read by ADO publishing and reporting.</summary>
public sealed class ScenarioOutcome
{
    public required string FeatureTitle { get; init; }
    public required string ScenarioTitle { get; init; }
    public string FeatureFile { get; init; } = "";
    public IReadOnlyList<string> Tags { get; init; } = Array.Empty<string>();
    public string Project { get; init; } = "";
    public int WorkerIndex { get; init; }
    public DateTimeOffset StartTime { get; init; }
    public double DurationMs { get; set; }
    public OutcomeStatus Status { get; set; }
    public string? SkipReason { get; set; }
    public string? ErrorMessage { get; set; }
    public string? StackTrace { get; set; }
    public string? FailedStep { get; set; }
    public List<StepOutcome> Steps { get; } = new();
    public List<Artifact> Artifacts { get; } = new();

    /// <summary>Extra key/values shown on the test in the report (e.g. the ADO bug id).</summary>
    public Dictionary<string, string> ExtraMeta { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>ADO test case id from a @TC_12345 tag (@TC12345 and @tc:12345 are accepted too).</summary>
    public int? TestCaseId => TagParser.TestCaseId(Tags);

    public string FullTitle => $"{FeatureTitle}: {ScenarioTitle}";

    /// <summary>Stable identity across attempts and runs (browser, file, feature, scenario incl. example values).</summary>
    public string Key => $"{Project}::{FeatureFile.Replace('\\', '/')}::{FeatureTitle} › {ScenarioTitle}";

    /// <summary>1 = first run, 2 = first retry... Set by <see cref="OutcomeStore.Add"/>.</summary>
    public int Attempt { get; set; } = 1;
}

public sealed class StepOutcome
{
    public required string Keyword { get; init; }
    public required string Text { get; init; }
    public double DurationMs { get; init; }
    public string? Error { get; init; }
    public bool Skipped { get; init; }
    public string Title => $"{Keyword.Trim()} {Text}";
}

public static partial class TagParser
{
    [GeneratedRegex(@"^@?(?:TC_?|tc[:=])(\d+)$", RegexOptions.IgnoreCase)]
    private static partial Regex TestCaseTag();

    [GeneratedRegex(@"^@?([a-z_-]+)[:=](.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex KeyValueTag();

    public static int? TestCaseId(IEnumerable<string> tags)
    {
        foreach (var tag in tags)
        {
            var m = TestCaseTag().Match(tag);
            if (m.Success && int.TryParse(m.Groups[1].Value, out var id)) return id;
        }
        return null;
    }

    /// <summary>Reads key:value tags (@priority:P1, @owner:qa) for the given keys.</summary>
    public static Dictionary<string, string> KeyValues(IEnumerable<string> tags, IEnumerable<string> keys)
    {
        var wanted = new HashSet<string>(keys, StringComparer.OrdinalIgnoreCase);
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var tag in tags)
        {
            var m = KeyValueTag().Match(tag);
            if (m.Success && wanted.Contains(m.Groups[1].Value)) result[m.Groups[1].Value.ToLowerInvariant()] = m.Groups[2].Value;
            else if (Regex.IsMatch(tag.TrimStart('@'), "^P[0-4]$", RegexOptions.IgnoreCase) && !result.ContainsKey("priority"))
                result["priority"] = tag.TrimStart('@').ToUpperInvariant();
        }
        return result;
    }

    /// <summary>ADO priority 1-4 from a P0-P4 tag, or null.</summary>
    public static int? AdoPriority(IEnumerable<string> tags) =>
        KeyValues(tags, new[] { "priority" }).TryGetValue("priority", out var p) && p.Length == 2 && char.IsDigit(p[1])
            ? Math.Clamp(p[1] - '0', 1, 4)
            : null;
}
