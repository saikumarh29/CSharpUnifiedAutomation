using System.Text;
using Framework.Core.AzureDevOps;
using Framework.Core.Config;

// Fetches manual test cases from Azure DevOps and writes Reqnroll feature files (one scenario per test case,
// tagged @TC_<id> so results flow back to the same test case). Uses the framework's config for org/project/PAT.
//
//   dotnet run --project tools/AdoSync -- --test-case 123456 123457 --feature "Demo shop login"
//   dotnet run --project tools/AdoSync -- --suite 123456:123458 --out tests/Framework.Tests/Features/Imported
//
// Generated steps are a starting point: review the wording, reuse existing step definitions, then implement the rest.

var opts = Options.Parse(args);
if (opts is null) return 1;

var repoRoot = PathResolver.RepoRoot;
var configDir = opts.ConfigDir ?? Path.Combine(repoRoot, "tests", "Framework.Tests", "Config");
var settings = ConfigManager.Build(configDir);
if (!settings.AzureDevOps.HasConnection)
{
    Console.Error.WriteLine("AzureDevOps:OrganizationUrl, Project and Pat must be set (Pat via AzureDevOps__Pat in Config/environments/<env>.local.env, the root .env, or AF_AzureDevOps__Pat).");
    return 1;
}

using var client = new AdoClient(settings.AzureDevOps);
var reader = new AdoTestCaseReader(client);

var ids = new List<int>(opts.TestCaseIds);
if (opts.Suite is { } suite)
{
    var suiteIds = await reader.GetSuiteTestCaseIdsAsync(suite.PlanId, suite.SuiteId);
    Console.WriteLine($"Suite {suite.SuiteId} of plan {suite.PlanId}: {suiteIds.Count} test case(s)");
    ids.AddRange(suiteIds);
}
if (ids.Count == 0) { Console.Error.WriteLine("No test cases to fetch."); return 1; }

var testCases = new List<AdoTestCase>();
foreach (var id in ids.Distinct())
{
    var tc = await reader.GetTestCaseAsync(id);
    Console.WriteLine($"  {id}: {tc.Title} ({tc.Steps.Count} steps, {tc.State})");
    testCases.Add(tc);
}

var featureTitle = opts.FeatureTitle ?? (opts.Suite is not null ? $"Imported suite {opts.Suite.Value.SuiteId}" : testCases[0].Title);
var outDir = Path.GetFullPath(opts.OutDir ?? Path.Combine(repoRoot, "tests", "Framework.Tests", "Features", "Imported"));
Directory.CreateDirectory(outDir);
var file = Path.Combine(outDir, PathResolver.SafeFileName(featureTitle.Replace(' ', '_'), 80) + ".feature");
if (File.Exists(file) && !opts.Force)
{
    Console.Error.WriteLine($"{file} exists. Use --force to overwrite.");
    return 1;
}

await File.WriteAllTextAsync(file, FeatureWriter.Write(featureTitle, testCases, client), new UTF8Encoding(false));
Console.WriteLine($"Wrote {file}");
return 0;

static class FeatureWriter
{
    public static string Write(string title, IReadOnlyList<AdoTestCase> testCases, AdoClient client)
    {
        var sb = new StringBuilder();
        sb.AppendLine("@ui @imported");
        sb.AppendLine($"Feature: {title}");
        sb.AppendLine($"  # Generated from Azure DevOps on {DateTime.Now:yyyy-MM-dd}. Review the steps before committing.");
        foreach (var tc in testCases)
        {
            sb.AppendLine();
            var tags = new List<string> { $"@TC_{tc.Id}" };
            if (tc.Priority is { } p) tags.Add($"@priority:P{p}");
            tags.AddRange(tc.Tags.Select(t => "@" + t.Replace(' ', '_')));
            sb.AppendLine("  " + string.Join(' ', tags));
            sb.AppendLine($"  Scenario: {tc.Title}");
            sb.AppendLine($"    # {client.WorkItemWebUrl(tc.Id)}");
            if (tc.Steps.Count == 0)
            {
                sb.AppendLine("    # TODO: the test case has no steps in ADO");
                continue;
            }

            for (var i = 0; i < tc.Steps.Count; i++)
            {
                var step = tc.Steps[i];
                var keyword = i == 0 ? "Given" : i == 1 ? "When" : "And";
                if (!string.IsNullOrWhiteSpace(step.Action)) sb.AppendLine($"    {keyword} {Clean(step.Action)}");
                if (!string.IsNullOrWhiteSpace(step.ExpectedResult)) sb.AppendLine($"    Then {Clean(step.ExpectedResult)}");
            }
        }
        return sb.ToString();
    }

    private static string Clean(string text) => text.Replace("\r", " ").Replace("\n", " ").Trim().TrimEnd('.');
}

sealed record Options(List<int> TestCaseIds, (int PlanId, int SuiteId)? Suite, string? OutDir, string? FeatureTitle, string? ConfigDir, bool Force)
{
    public static Options? Parse(string[] args)
    {
        var ids = new List<int>();
        (int, int)? suite = null;
        string? outDir = null, title = null, configDir = null;
        var force = false;
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--test-case" or "-t":
                    while (i + 1 < args.Length && int.TryParse(args[i + 1], out var id)) { ids.Add(id); i++; }
                    break;
                case "--suite" or "-s":
                    var parts = args[++i].Split(':');
                    if (parts.Length != 2 || !int.TryParse(parts[0], out var plan) || !int.TryParse(parts[1], out var s)) return Usage();
                    suite = (plan, s);
                    break;
                case "--out" or "-o": outDir = args[++i]; break;
                case "--feature" or "-f": title = args[++i]; break;
                case "--config-dir": configDir = args[++i]; break;
                case "--force": force = true; break;
                default: return Usage();
            }
        }
        return ids.Count == 0 && suite is null ? Usage() : new Options(ids, suite, outDir, title, configDir, force);
    }

    private static Options? Usage()
    {
        Console.Error.WriteLine("""
            AdoSync – create Reqnroll feature files from Azure DevOps test cases

              --test-case, -t <id> [<id>...]   one or more test case ids
              --suite, -s <planId>:<suiteId>   every test case in a suite
              --feature, -f <title>            feature title (default: first test case / suite)
              --out, -o <dir>                  output folder (default: tests/Framework.Tests/Features/Imported)
              --config-dir <dir>               framework Config folder (default: tests/Framework.Tests/Config)
              --force                          overwrite an existing file
            Environment: TEST_ENV picks the environment file, as for the tests.
            """);
        return null;
    }
}
