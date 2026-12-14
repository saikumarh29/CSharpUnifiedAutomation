using Framework.Core.AzureDevOps;
using Framework.Core.Browser;
using Framework.Core.Config;
using Framework.Core.Logging;
using Framework.Core.Reporting;
using Framework.Tests.Support;
using Microsoft.Playwright;
using NUnit.Framework;
using Reqnroll;

namespace Framework.Tests.Hooks;

/// <summary>Once per run: load config for the chosen environment, set up browsers, ADO and the report; tear them down at the end.</summary>
[Binding]
public static class TestRunHooks
{
    [BeforeTestRun(Order = 0)]
    public static void BeforeTestRun()
    {
        // runsettings <TestRunParameters> override config: <Parameter name="Browser:Headless" value="false" />
        var overrides = TestContext.Parameters.Names.ToDictionary(n => n, n => TestContext.Parameters[n]);
        var settings = ConfigManager.Load(overrides: overrides);
        TestRunContext.Settings = settings;

        Log.Info($"Environment: {settings.Environment} | Base URL: {settings.App.BaseUrl} | Browser: {settings.Browser.Name} " +
                 $"(headless={settings.Browser.Headless}) | Screenshots: {settings.Evidence.Screenshot} | Trace: {settings.Evidence.Trace}");

        Assertions.SetDefaultExpectTimeout(settings.Timeouts.ExpectMs);
        if (settings.Browser.AutoInstall) BrowserPool.EnsureInstalled(settings.Browser);
        TestRunContext.BrowserPool = new BrowserPool(settings.Browser);
        TestRunContext.AppiumServer = new Framework.Core.Appium.AppiumServer(settings.Appium);

        if (settings.Reporting.Enabled) TestRunContext.Report = new ReportingLabsWriter(settings);

        var ado = settings.AzureDevOps;
        if (ado.Enabled || ado.BugCreationEnabled)
        {
            TestRunContext.AdoClient = new AdoClient(ado);
            if (ado.Enabled)
                TestRunContext.AdoPublisher = new AdoTestResultPublisher(TestRunContext.AdoClient, ado, settings.Environment);
            if (ado.BugCreationEnabled)
                TestRunContext.AdoBugs = new AdoBugService(TestRunContext.AdoClient, settings);
            Log.Info($"Azure DevOps: results={(ado.Enabled ? $"on (plan {ado.TestPlanId}, {ado.ResultMode})" : "off")}, bugs={(ado.BugCreationEnabled ? "on" : "off")}");
        }
    }

    [AfterTestRun]
    public static async Task AfterTestRun()
    {
        var groups = TestRunContext.Outcomes.Groups();
        var flaky = groups.Count(g => g.IsFlaky);
        var retried = groups.Count(g => g.Attempts.Count > 1);
        Log.Info($"Run finished: {groups.Count} scenario(s), {groups.Count(g => g.Final.Status == Core.Model.OutcomeStatus.Failed)} failed " +
                 $"after retries, {retried} retried, {flaky} flaky (passed on retry).");

        await AdoRunFinalizer.PublishAsync(groups, TestRunContext.AdoPublisher, TestRunContext.AdoBugs);
        if (TestRunContext.AdoPublisher is { } publisher)
        {
            try { await publisher.CompleteRunAsync(); }
            catch (Exception ex) { Log.Error("Completing the ADO test run failed", ex); }
        }

        try { TestRunContext.Report?.Finish(groups); }
        catch (Exception ex) { Log.Error("Writing the reporting-labs report failed", ex); }

        TestRunContext.AdoClient?.Dispose();
        if (TestRunContext.BrowserPool is { } pool) await pool.DisposeAsync();
        if (TestRunContext.AppiumServer is { } appium) await appium.DisposeAsync();
    }
}
