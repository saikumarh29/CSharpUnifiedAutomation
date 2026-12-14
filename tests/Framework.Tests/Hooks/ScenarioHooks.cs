using System.Diagnostics;
using System.Text.RegularExpressions;
using Framework.Core.Api;
using Framework.Core.Appium;
using Framework.Core.Browser;
using Framework.Core.Config;
using Framework.Core.Logging;
using Framework.Core.Model;
using Framework.Core.Utils;
using Framework.Tests.Support;
using Microsoft.Playwright;
using NUnit.Framework;
using Reqnroll;
using Reqnroll.BoDi;

namespace Framework.Tests.Hooks;

/// <summary>
/// Per scenario: opens the session the scenario needs, registers what page/screen/API objects need in Reqnroll's DI,
/// captures evidence, then records the outcome (report and ADO are produced after the run).
/// <list type="bullet">
///   <item>default: isolated browser context (CommonActions)</item>
///   <item>@mobile: Appium session with Appium:MobileProfile (AppActions)</item>
///   <item>@desktop: Appium session with Appium:DesktopProfile (AppActions)</item>
///   <item>@api: no browser, RestAssured-based ApiActions</item>
/// </list>
/// </summary>
[Binding]
public sealed class ScenarioHooks(
    ScenarioContext scenarioContext,
    FeatureContext featureContext,
    IObjectContainer container,
    IReqnrollOutputHelper output)
{
    private static readonly Regex WorkerNumber = new(@"\d+$");
    private readonly Stopwatch _stepTimer = new();
    private IScenarioSession? _session;
    private ScenarioOutcome _outcome = null!;
    private Stopwatch _scenarioTimer = null!;
    private bool _errorAssigned;
    private CaptureMode _screenshotMode;
    private bool _skipped;

    private FrameworkSettings Settings => TestRunContext.Settings;

    [BeforeScenario(Order = 0)]
    public async Task BeforeScenario()
    {
        var info = scenarioContext.ScenarioInfo;
        var tags = info.CombinedTags.Distinct().ToList();
        bool Has(string tag) => tags.Contains(tag, StringComparer.OrdinalIgnoreCase);
        var kind = Has("api") ? SessionKind.Api : Has("mobile") ? SessionKind.Mobile : Has("desktop") ? SessionKind.Desktop : SessionKind.Web;

        // @screenshots on a feature or scenario = a screenshot after every step (the whole flow), whatever the global mode.
        _screenshotMode = Has("screenshots") ? CaptureMode.Always : Settings.Evidence.Screenshot;

        if (SkipReason(tags, kind) is { } reason)
        {
            _skipped = true;
            container.Resolve<Reqnroll.UnitTestProvider.IUnitTestRuntimeProvider>().TestIgnore(reason);
            return;
        }

        _outcome = new ScenarioOutcome
        {
            FeatureTitle = featureContext.FeatureInfo.Title,
            ScenarioTitle = OutlineTitle(info),
            FeatureFile = FeatureFile(),
            Tags = tags,
            // Replaced by the session's own platform name (chromium, android, windows, api) once it has started;
            // kept when starting it fails, so the failure still shows under the right project.
            Project = kind switch
            {
                SessionKind.Api => "api",
                SessionKind.Mobile => Settings.Appium.MobileProfile,
                SessionKind.Desktop => Settings.Appium.DesktopProfile,
                _ => TestRunContext.BrowserPool.BrowserName,
            },
            WorkerIndex = WorkerIndex(),
            StartTime = DateTimeOffset.Now,
        };
        _scenarioTimer = Stopwatch.StartNew();
        container.RegisterInstanceAs(Settings);

        switch (kind)
        {
            case SessionKind.Api:
                var api = new ApiSession(Settings, info.Title);
                container.RegisterInstanceAs(api);
                container.RegisterInstanceAs(api.Actions);
                _session = api;
                break;

            case SessionKind.Mobile or SessionKind.Desktop:
                var profile = kind == SessionKind.Mobile ? Settings.Appium.MobileProfile : Settings.Appium.DesktopProfile;
                var app = await AppiumSession.StartAsync(TestRunContext.AppiumServer, Settings, profile, info.Title);
                container.RegisterInstanceAs(app);
                container.RegisterInstanceAs(new AppActions(app.Driver, Settings));
                _session = app;
                break;

            default:
                var web = await BrowserSession.StartAsync(TestRunContext.BrowserPool, Settings, info.Title);
                container.RegisterInstanceAs(web);
                container.RegisterInstanceAs(web.Page);
                container.RegisterInstanceAs(new CommonActions(web.Page, Settings));
                _session = web;
                break;
        }
    }

    private enum SessionKind { Web, Api, Mobile, Desktop }

    /// <summary>Why this scenario must not run with the current config, or null when it can run.</summary>
    private string? SkipReason(IReadOnlyCollection<string> tags, SessionKind kind)
    {
        // @app:<name> = scenario belongs to one application; skip it when the environment points at another one.
        var app = TagParser.KeyValues(tags, new[] { "app" }).GetValueOrDefault("app");
        if (app is not null && !string.IsNullOrEmpty(Settings.App.Name) && !app.Equals(Settings.App.Name, StringComparison.OrdinalIgnoreCase))
            return $"Scenario is for app '{app}'; environment '{Settings.Environment}' is '{Settings.App.Name}'.";

        // Mobile: runs when an emulator/phone is connected (or a device cloud is configured), skipped otherwise.
        if (kind == SessionKind.Mobile && Framework.Core.Appium.DeviceDetector.MobileUnavailableReason(Settings.Appium) is { } noDevice)
            return noDevice;

        if (kind == SessionKind.Desktop)
        {
            var platform = Settings.Appium.Profiles.GetValueOrDefault(Settings.Appium.DesktopProfile)?.GetValueOrDefault("platformName") ?? "";
            if (platform.Equals("Windows", StringComparison.OrdinalIgnoreCase) && !OperatingSystem.IsWindows() ||
                platform.Equals("Mac", StringComparison.OrdinalIgnoreCase) && !OperatingSystem.IsMacOS())
                return $"Desktop profile '{Settings.Appium.DesktopProfile}' needs {platform}; this machine is {System.Runtime.InteropServices.RuntimeInformation.OSDescription}.";
        }
        return null;
    }

    [BeforeStep]
    public void BeforeStep() => _stepTimer.Restart();

    [AfterStep]
    public async Task AfterStep()
    {
        if (_skipped) return;
        var step = scenarioContext.StepContext.StepInfo;
        var error = scenarioContext.TestError;
        string? stepError = null;
        if (error is not null && !_errorAssigned)
        {
            stepError = FirstLine(error.Message);
            _errorAssigned = true;
            _outcome.FailedStep = $"{step.StepDefinitionType} {step.Text}";
        }

        _outcome.Steps.Add(new StepOutcome
        {
            Keyword = step.StepDefinitionType.ToString(),
            Text = step.Text,
            DurationMs = _stepTimer.Elapsed.TotalMilliseconds,
            Error = stepError,
        });

        if (_session is not null && _screenshotMode == CaptureMode.Always && stepError is null)
            await _session.CaptureScreenshotAsync($"{step.StepDefinitionType} {step.Text}");
    }

    [AfterScenario(Order = 0)]
    public async Task AfterScenario()
    {
        if (_skipped) return;
        var status = scenarioContext.ScenarioExecutionStatus;
        _outcome.DurationMs = _scenarioTimer.Elapsed.TotalMilliseconds;
        _outcome.Status = status switch
        {
            ScenarioExecutionStatus.OK => OutcomeStatus.Passed,
            ScenarioExecutionStatus.Skipped => OutcomeStatus.Skipped,
            _ => OutcomeStatus.Failed,
        };
        if (status == ScenarioExecutionStatus.Skipped) _outcome.SkipReason = scenarioContext.TestError?.Message ?? "Skipped";

        if (_outcome.Status == OutcomeStatus.Failed)
        {
            var error = scenarioContext.TestError;
            _outcome.ErrorMessage = error?.Message ?? $"Scenario ended with status {status} (undefined or pending step?)";
            _outcome.StackTrace = error?.StackTrace;
            _outcome.FailedStep ??= scenarioContext.StepContext?.StepInfo is { } s ? $"{s.StepDefinitionType} {s.Text}" : null;
        }

        await CollectEvidenceAsync();

        // ADO results, bugs and the report are produced after the run from the FINAL attempt of each scenario
        // (TestRunHooks.AfterTestRun), so a scenario that passes on retry never files a bug.
        var attempt = TestRunContext.Outcomes.Add(_outcome);
        Log.Info($"Scenario '{_outcome.ScenarioTitle}' attempt {attempt} → {_outcome.Status} in {_outcome.DurationMs / 1000:0.0}s" +
                 (_outcome.Status == OutcomeStatus.Failed ? $" ({FirstLine(_outcome.ErrorMessage ?? "")})" : ""));
    }

    private async Task CollectEvidenceAsync()
    {
        if (_session is null) return;
        var failed = _outcome.Status == OutcomeStatus.Failed;
        try
        {
            if (failed && _screenshotMode != CaptureMode.Never)
                await _session.CaptureScreenshotAsync("Failure screenshot");
            else if (!failed && _screenshotMode == CaptureMode.Always)
                await _session.CaptureScreenshotAsync("Final state");

            await _session.FinishAsync(failed);
        }
        finally
        {
            await _session.DisposeAsync();
        }

        _outcome.Artifacts.AddRange(_session.Artifacts);
        foreach (var artifact in _session.Artifacts)
        {
            TestContext.AddTestAttachment(artifact.Path, artifact.Name);   // shows in the TRX / ADO pipeline Tests tab
            output.AddAttachment(artifact.Path);
        }
    }

    /// <summary>Reqnroll does not expose the .feature path, so it is looked up by the "Feature:" title (cached per run).</summary>
    private static readonly Lazy<Dictionary<string, string>> FeatureFilesByTitle = new(() =>
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var root = PathResolver.RepoRoot;
        foreach (var file in Directory.EnumerateFiles(root, "*.feature", SearchOption.AllDirectories)
                     .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") &&
                                 !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")))
        {
            var titleLine = File.ReadLines(file).Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith("Feature:"));
            if (titleLine is not null) map.TryAdd(titleLine["Feature:".Length..].Trim(), Path.GetRelativePath(root, file).Replace('\\', '/'));
        }
        return map;
    });

    private string FeatureFile()
    {
        var info = featureContext.FeatureInfo;
        if (FeatureFilesByTitle.Value.TryGetValue(info.Title, out var path)) return path;
        var folder = info.FolderPath?.Replace('\\', '/').Trim('/') ?? "";
        return string.IsNullOrEmpty(folder) ? $"{info.Title}.feature" : $"{folder}/{info.Title}.feature";
    }

    private static int WorkerIndex()
    {
        var id = TestContext.CurrentContext.WorkerId;
        // NUnit names workers "ParallelWorker#1".."#N"; the report expects 0-based indices.
        return id is not null && WorkerNumber.Match(id) is { Success: true } m ? Math.Max(0, int.Parse(m.Value) - 1) : 0;
    }

    /// <summary>
    /// Scenario Outline rows share a title: fill its &lt;placeholders&gt; with the row's values,
    /// or append the values when the title has none, so each row is its own test in ADO and the report.
    /// </summary>
    private static string OutlineTitle(ScenarioInfo info)
    {
        if (info.Arguments.Count == 0) return info.Title;
        var title = info.Title;
        var usedPlaceholder = false;
        foreach (System.Collections.DictionaryEntry arg in info.Arguments)
        {
            var placeholder = $"<{arg.Key}>";
            if (!title.Contains(placeholder)) continue;
            title = title.Replace(placeholder, arg.Value?.ToString());
            usedPlaceholder = true;
        }
        return usedPlaceholder ? title : $"{title} ({string.Join(", ", info.Arguments.Values.Cast<object>())})";
    }

    private static string FirstLine(string message) => message.Split('\n')[0].Trim();
}
