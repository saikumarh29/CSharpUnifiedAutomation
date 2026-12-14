using System.Net;
using System.Text.Json.Nodes;
using Framework.Core.AzureDevOps;
using Framework.Core.Browser;
using Framework.Core.Config;
using Framework.Core.Model;
using NUnit.Framework;

namespace Framework.Core.Tests;

public class AdoTests
{
    private static AzureDevOpsSettings Settings(AdoResultMode mode = AdoResultMode.TestRun) => new()
    {
        Enabled = true, BugCreationEnabled = true, OrganizationUrl = "https://dev.azure.com/org", Project = "proj",
        Pat = "pat", TestPlanId = 100, ResultMode = mode,
    };

    private static ScenarioOutcome Outcome(OutcomeStatus status, int tc = 555, string? screenshot = null)
    {
        var o = new ScenarioOutcome
        {
            FeatureTitle = "Login", ScenarioTitle = "Log on", FeatureFile = "Features/Login.feature",
            Tags = new[] { "ui", $"TC_{tc}", "priority:P1" }, Project = "chromium", StartTime = DateTimeOffset.Now,
            DurationMs = 1234, Status = status,
            ErrorMessage = status == OutcomeStatus.Failed ? "Locator expected to be visible" : null,
            FailedStep = status == OutcomeStatus.Failed ? "Then I should be on the home page" : null,
        };
        o.Steps.Add(new StepOutcome { Keyword = "Given", Text = "I am on the login page", DurationMs = 10 });
        if (screenshot is not null) o.Artifacts.Add(new Artifact("Failure screenshot", screenshot, "image/png"));
        return o;
    }

    [Test]
    public async Task TestRun_mode_creates_one_run_for_parallel_scenarios_and_posts_results_with_the_test_point()
    {
        var fake = new FakeAdo()
            .On("POST", "_apis/test/points", """{"value":[{"id":9001,"testPlan":{"id":"100"},"suite":{"id":"7"}},{"id":9002,"testPlan":{"id":"999"},"suite":{"id":"8"}}]}""")
            .On("POST", "_apis/test/runs?", """{"id":42}""")
            .On("POST", "_apis/test/Runs/42/results", """{"value":[{"id":100000}]}""")
            .On("PATCH", "_apis/test/runs/42", "{}");
        using var client = new AdoClient(Settings(), fake);
        var publisher = new AdoTestResultPublisher(client, Settings(), "qa");

        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => publisher.PublishAsync(Outcome(OutcomeStatus.Passed))));
        await publisher.CompleteRunAsync();

        Assert.That(fake.Calls("POST", "_apis/test/runs?").Count(), Is.EqualTo(1), "exactly one test run");
        Assert.That(fake.Calls("POST", "_apis/test/points").Count(), Is.EqualTo(1), "point lookup cached per test case");
        var results = fake.Calls("POST", "_apis/test/Runs/42/results").ToList();
        Assert.That(results, Has.Count.EqualTo(8));
        var first = JsonNode.Parse(results[0].Body)!.AsArray().Single()!;
        Assert.That((string?)first["testPoint"]!["id"], Is.EqualTo("9001"), "only the point of our plan");
        Assert.That((string?)first["outcome"], Is.EqualTo("Passed"));
        Assert.That(fake.Calls("PATCH", "_apis/test/runs/42").Single().Body, Does.Contain("Completed"));
        Assert.That(fake.Requests.All(r => r.Url.Contains("api-version=")), "every call has an api-version");
    }

    [Test]
    public async Task Falls_back_to_walking_suites_when_the_point_query_finds_nothing()
    {
        var fake = new FakeAdo()
            .On("POST", "_apis/test/points", """{"value":[]}""")
            .On("GET", "Plans/100/suites", """{"value":[{"id":1},{"id":2}]}""")
            .On("GET", "Suites/1/TestPoint", """{"value":[]}""")
            .On("GET", "Suites/2/TestPoint", """{"value":[{"id":77}]}""")
            .On("PATCH", "Suites/2/points/77", "{}");
        using var client = new AdoClient(Settings(AdoResultMode.TestPoint), fake);
        var publisher = new AdoTestResultPublisher(client, Settings(AdoResultMode.TestPoint), "qa");

        await publisher.PublishAsync(Outcome(OutcomeStatus.Failed));

        var patch = fake.Calls("PATCH", "_apis/test/Plans/100/Suites/2/points/77").Single();
        Assert.That(patch.Body, Does.Contain("\"outcome\":\"Failed\""));
        Assert.That(fake.Calls("POST", "_apis/test/runs").Count(), Is.Zero, "TestPoint mode creates no run");
    }

    [Test]
    public async Task Bug_is_created_with_repro_steps_priority_link_to_test_case_and_screenshot()
    {
        var png = Path.Combine(TestContext.CurrentContext.WorkDirectory, "fail.png");
        await File.WriteAllBytesAsync(png, new byte[] { 137, 80, 78, 71 });
        var fake = new FakeAdo()
            .On("POST", "_apis/wit/wiql", """{"workItems":[]}""")
            .On("POST", "_apis/wit/attachments", """{"url":"https://dev.azure.com/org/_apis/wit/attachments/abc"}""")
            .On("POST", "_apis/wit/workitems/$Bug", """{"id":321}""");
        var settings = new FrameworkSettings { Environment = "qa", AzureDevOps = Settings() };
        using var client = new AdoClient(settings.AzureDevOps, fake);

        var id = await new AdoBugService(client, settings).ReportFailureAsync(Outcome(OutcomeStatus.Failed, screenshot: png));

        Assert.That(id, Is.EqualTo(321));
        var create = fake.Calls("POST", "_apis/wit/workitems/$Bug").Single();
        Assert.That(create.ContentType, Is.EqualTo("application/json-patch+json"));
        var ops = JsonNode.Parse(create.Body)!.AsArray();
        string? Field(string path) => ops.FirstOrDefault(o => (string?)o!["path"] == path)?["value"]?.ToString();
        Assert.That(Field("/fields/System.Title"), Is.EqualTo("[Automation][QA] Login: Log on failed"));
        Assert.That(Field("/fields/Microsoft.VSTS.Common.Priority"), Is.EqualTo("1"), "@priority:P1 → 1");
        Assert.That(Field("/fields/Microsoft.VSTS.TCM.ReproSteps"), Does.Contain("Locator expected to be visible"));
        var relations = ops.Where(o => (string?)o!["path"] == "/relations/-").Select(o => o!["value"]!).ToList();
        Assert.That(relations.Any(r => (string?)r["rel"] == "Microsoft.VSTS.Common.TestedBy-Reverse" && ((string?)r["url"])!.EndsWith("/workItems/555")));
        Assert.That(relations.Any(r => (string?)r["rel"] == "AttachedFile"));
        Assert.That(fake.Calls("POST", "_apis/wit/attachments").Single().ContentType, Is.EqualTo("application/octet-stream"));
    }

    [Test]
    public async Task Existing_open_bug_gets_a_comment_instead_of_a_duplicate()
    {
        var fake = new FakeAdo()
            .On("POST", "_apis/wit/wiql", """{"workItems":[{"id":888}]}""")
            .On("POST", "workItems/888/comments", """{"id":1}""");
        var settings = new FrameworkSettings { Environment = "qa", AzureDevOps = Settings() };
        using var client = new AdoClient(settings.AzureDevOps, fake);

        var id = await new AdoBugService(client, settings).ReportFailureAsync(Outcome(OutcomeStatus.Failed));

        Assert.That(id, Is.EqualTo(888));
        Assert.That(fake.Calls("POST", "$Bug"), Is.Empty);
        var wiql = (string?)JsonNode.Parse(fake.Calls("POST", "_apis/wit/wiql").Single().Body)!["query"];
        Assert.That(wiql, Does.Contain("[System.Title] = '[Automation][QA] Login: Log on failed'"));
    }

    [Test]
    public async Task After_retries_only_the_final_attempt_is_published_and_only_real_failures_file_bugs()
    {
        var fake = new FakeAdo()
            .On("POST", "_apis/test/points", """{"value":[{"id":9001,"testPlan":{"id":"100"},"suite":{"id":"7"}}]}""")
            .On("POST", "_apis/test/runs?", """{"id":42}""")
            .On("POST", "_apis/test/Runs/42/results", """{"value":[{"id":1}]}""")
            .On("POST", "_apis/wit/wiql", """{"workItems":[]}""")
            .On("POST", "_apis/wit/workitems/$Bug", """{"id":321}""");
        var settings = new FrameworkSettings { Environment = "qa", AzureDevOps = Settings() };
        using var client = new AdoClient(settings.AzureDevOps, fake);
        var publisher = new AdoTestResultPublisher(client, settings.AzureDevOps, "qa");
        var bugs = new AdoBugService(client, settings);

        var store = new OutcomeStore();
        // Flaky: fails, then passes on retry.
        store.Add(Outcome(OutcomeStatus.Failed, tc: 1));
        store.Add(Outcome(OutcomeStatus.Passed, tc: 1));
        // Still failing after 3 attempts (different scenario title → different key).
        foreach (var _ in Enumerable.Range(0, 3))
        {
            var o = Outcome(OutcomeStatus.Failed, tc: 2);
            store.Add(new ScenarioOutcome
            {
                FeatureTitle = o.FeatureTitle, ScenarioTitle = "Always broken", FeatureFile = o.FeatureFile, Tags = new[] { "TC_2" },
                Project = o.Project, StartTime = DateTimeOffset.Now, Status = OutcomeStatus.Failed, ErrorMessage = "boom",
            });
        }

        var groups = store.Groups();
        Assert.That(groups, Has.Count.EqualTo(2));
        Assert.That(groups.Single(g => g.Final.ScenarioTitle == "Log on").IsFlaky, Is.True);
        Assert.That(groups.Single(g => g.Final.ScenarioTitle == "Always broken").Attempts, Has.Count.EqualTo(3));

        await AdoRunFinalizer.PublishAsync(groups, publisher, bugs);

        Assert.That(fake.Calls("POST", "$Bug").Count(), Is.EqualTo(1), "one bug, only for the scenario that never passed");
        var results = fake.Calls("POST", "_apis/test/Runs/42/results").Select(r => JsonNode.Parse(r.Body)!.AsArray().Single()!).ToList();
        Assert.That(results, Has.Count.EqualTo(2), "one result per scenario, not per attempt");
        var flaky = results.Single(r => (string?)r["testCase"]!["id"] == "1");
        Assert.That((string?)flaky["outcome"], Is.EqualTo("Passed"));
        Assert.That((string?)flaky["comment"], Does.Contain("Flaky"));
        Assert.That((string?)results.Single(r => (string?)r["testCase"]!["id"] == "2")["outcome"], Is.EqualTo("Failed"));
    }

    [Test]
    public void Bad_pat_203_sign_in_page_is_reported_clearly()
    {
        var fake = new FakeAdo().On("GET", "workitems/1", "<html>sign in</html>", HttpStatusCode.NonAuthoritativeInformation);
        using var client = new AdoClient(Settings(), fake);
        var ex = Assert.ThrowsAsync<AdoException>(() => client.GetAsync("_apis/wit/workitems/1"));
        Assert.That(ex!.Message, Does.Contain("rejected the PAT"));
    }

    [Test]
    public void Test_case_steps_xml_is_parsed_to_actions_and_expected_results()
    {
        const string xml = """
            <steps id="0" last="3">
              <step id="2" type="ActionStep"><parameterizedString isformatted="true">&lt;DIV&gt;Open the &lt;B&gt;login&lt;/B&gt; page&lt;/DIV&gt;</parameterizedString><parameterizedString isformatted="true">&lt;P&gt;Login form shown&lt;/P&gt;</parameterizedString><description/></step>
              <compref id="3" ref="12345"></compref>
            </steps>
            """;
        var steps = AdoTestCaseReader.ParseSteps(xml);
        Assert.That(steps, Has.Count.EqualTo(2));
        Assert.That(steps[0].Action, Is.EqualTo("Open the login page"));
        Assert.That(steps[0].ExpectedResult, Is.EqualTo("Login form shown"));
        Assert.That(steps[1].Action, Does.Contain("shared steps 12345"));
    }
}
