using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Framework.Core.AzureDevOps;

/// <summary>Reads manual test cases (title, steps, tags, priority) from ADO so they can be turned into feature files.</summary>
public sealed partial class AdoTestCaseReader(AdoClient client)
{
    public async Task<AdoTestCase> GetTestCaseAsync(int id)
    {
        var wi = await client.GetAsync($"_apis/wit/workitems/{id}?$expand=fields");
        var f = wi["fields"] ?? new JsonObject();

        return new AdoTestCase(
            id,
            (string?)f["System.Title"] ?? $"Test case {id}",
            (string?)f["System.State"] ?? "",
            ((string?)f["System.Tags"] ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            (int?)f["Microsoft.VSTS.Common.Priority"],
            HtmlToText((string?)f["System.Description"]),
            ParseSteps((string?)f["Microsoft.VSTS.TCM.Steps"]));
    }

    /// <summary>Test case ids in one suite of a test plan.</summary>
    public async Task<IReadOnlyList<int>> GetSuiteTestCaseIdsAsync(int planId, int suiteId)
    {
        var response = await client.GetAsync($"_apis/testplan/Plans/{planId}/Suites/{suiteId}/TestCase");
        return response["value"]?.AsArray()
            .Select(t => (int?)t?["workItem"]?["id"])
            .OfType<int>()
            .ToList() ?? new List<int>();
    }

    /// <summary>Parses the Microsoft.VSTS.TCM.Steps XML (action / expected result pairs; shared steps are noted).</summary>
    public static IReadOnlyList<AdoTestStep> ParseSteps(string? stepsXml)
    {
        if (string.IsNullOrWhiteSpace(stepsXml)) return Array.Empty<AdoTestStep>();
        var steps = new List<AdoTestStep>();
        foreach (var node in XDocument.Parse(stepsXml).Root!.Elements())
        {
            if (node.Name.LocalName == "compref")
            {
                steps.Add(new AdoTestStep($"(shared steps {node.Attribute("ref")?.Value})", ""));
                continue;
            }
            if (node.Name.LocalName != "step") continue;
            var parts = node.Elements().Where(e => e.Name.LocalName == "parameterizedString").Select(e => HtmlToText(e.Value)).ToList();
            steps.Add(new AdoTestStep(parts.ElementAtOrDefault(0) ?? "", parts.ElementAtOrDefault(1) ?? ""));
        }
        return steps;
    }

    public static string HtmlToText(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return "";
        var text = BreakTags().Replace(html, " ");
        text = AnyTag().Replace(text, "");
        text = WebUtility.HtmlDecode(text);
        return Spaces().Replace(text, " ").Trim();
    }

    [GeneratedRegex(@"<(br|/p|/div|/li)\s*/?>", RegexOptions.IgnoreCase)] private static partial Regex BreakTags();
    [GeneratedRegex("<[^>]+>")] private static partial Regex AnyTag();
    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();
}

public sealed record AdoTestCase(int Id, string Title, string State, IReadOnlyList<string> Tags, int? Priority,
    string Description, IReadOnlyList<AdoTestStep> Steps);

public sealed record AdoTestStep(string Action, string ExpectedResult);
