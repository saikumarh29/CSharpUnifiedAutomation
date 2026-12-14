using System.Text.Json.Serialization;

namespace Framework.Core.Reporting;

// Mirrors reporting-labs' ReportData (node_modules/reporting-labs/dist/types.d.ts), so "npx reporting-labs merge"
// renders the standard reporting-labs HTML report.

public sealed class RlReport
{
    public string Title { get; set; } = "";
    public long GeneratedAt { get; set; }
    public long StartTime { get; set; }
    public double Duration { get; set; }
    public Dictionary<string, string> Metadata { get; set; } = new();
    public List<string> Projects { get; set; } = new();
    public int Workers { get; set; }
    public Dictionary<string, int> Stats { get; set; } = new();
    public List<RlTest> Tests { get; set; } = new();
    public List<RlHistoryEntry> History { get; set; } = new();
    public bool Bdd { get; set; } = true;
    public string RootDir { get; set; } = "";
    public List<RlEnvRow> Env { get; set; } = new();
    public string RunStatus { get; set; } = "passed";
    public List<RlError> GlobalErrors { get; set; } = new();
    public List<object> GlobalOutput { get; set; } = new();
    public RlOptions Options { get; set; } = new();
}

public sealed class RlTest
{
    public string Id { get; set; } = "";
    public string Key { get; set; } = "";
    public string Title { get; set; } = "";
    public List<string> Path { get; set; } = new();
    public string File { get; set; } = "";
    public int Line { get; set; }
    public int Column { get; set; }
    public string Project { get; set; } = "";
    public List<string> Tags { get; set; } = new();
    public List<RlAnnotation> Annotations { get; set; } = new();
    public Dictionary<string, string> Meta { get; set; } = new();
    public string Outcome { get; set; } = "passed";
    public string ExpectedStatus { get; set; } = "passed";
    public double Duration { get; set; }
    public int Retries { get; set; }
    public List<RlResult> Results { get; set; } = new();
}

public sealed class RlAnnotation
{
    public string Type { get; set; } = "";
    public string? Description { get; set; }
}

public sealed class RlResult
{
    public int Retry { get; set; }
    public string Status { get; set; } = "passed";
    public double Duration { get; set; }
    public long StartTime { get; set; }
    public int WorkerIndex { get; set; }
    public List<RlError> Errors { get; set; } = new();
    public List<RlStep> Steps { get; set; } = new();
    public List<RlAttachment> Attachments { get; set; } = new();
    public List<string> Stdout { get; set; } = new();
    public List<string> Stderr { get; set; } = new();
    public List<object> Logs { get; set; } = new();
    public List<object> Data { get; set; } = new();
    public List<object> Api { get; set; } = new();
}

public sealed class RlError
{
    public string Message { get; set; } = "";
    public string? Stack { get; set; }
}

public sealed class RlStep
{
    public string Title { get; set; } = "";
    public string Category { get; set; } = "test.step";
    public double Duration { get; set; }
    public string? Error { get; set; }
    public string? Status { get; set; }
    public List<RlStep> Steps { get; set; } = new();
}

public sealed class RlAttachment
{
    public string Name { get; set; } = "";
    public string ContentType { get; set; } = "";
    public string? Src { get; set; }
    public long? Size { get; set; }
}

public sealed class RlHistoryEntry
{
    public long Time { get; set; }
    public double Duration { get; set; }
    public int Passed { get; set; }
    public int Failed { get; set; }
    public int Flaky { get; set; }
    public int Skipped { get; set; }
    public int Total { get; set; }
    public string? Label { get; set; }
    /// <summary>key → [code, duration]; codes p passed, f failed, k flaky, s skipped.</summary>
    public Dictionary<string, object[]>? Tests { get; set; }
}

public sealed class RlEnvRow
{
    public string K { get; set; } = "";
    public string V { get; set; } = "";
    public string? Href { get; set; }
}

public sealed class RlOptions
{
    public string? Logo { get; set; }
    public string Theme { get; set; } = "auto";
    public string Palette { get; set; } = "lab";
    public bool EmbedFonts { get; set; } = true;
    public List<object> Sections { get; set; } = new();
    public Dictionary<string, bool> Widgets { get; set; } = new[]
    {
        "runStrip", "outcome", "attention", "dimensions", "timeline", "durations", "tags", "slowest", "projects",
        "flaky", "environment", "skipped",
    }.ToDictionary(k => k, _ => true);
    public List<string> Dimensions { get; set; } = new();
    public Dictionary<string, string[]> DimensionOrder { get; set; } = new()
    {
        ["priority"] = new[] { "P0", "P1", "P2", "P3", "P4" },
        ["severity"] = new[] { "blocker", "critical", "major", "high", "medium", "normal", "minor", "low", "trivial" },
    };
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, string>? Project { get; set; }
    public Dictionary<string, string> Links { get; set; } = new();
    public string CustomCss { get; set; } = "";
    public bool EditorLinks { get; set; }
}
