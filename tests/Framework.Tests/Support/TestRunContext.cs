using Framework.Core.Appium;
using Framework.Core.AzureDevOps;
using Framework.Core.Browser;
using Framework.Core.Config;
using Framework.Core.Model;
using Framework.Core.Reporting;

namespace Framework.Tests.Support;

/// <summary>Objects shared by every scenario of one test run (all thread-safe). Created in TestRunHooks.</summary>
public static class TestRunContext
{
    public static FrameworkSettings Settings { get; set; } = null!;
    public static BrowserPool BrowserPool { get; set; } = null!;
    /// <summary>Appium server for @mobile/@desktop scenarios; only started when the first one runs.</summary>
    public static AppiumServer AppiumServer { get; set; } = null!;
    /// <summary>Every scenario attempt (retries included), grouped per scenario at the end of the run.</summary>
    public static OutcomeStore Outcomes { get; } = new();
    public static ReportingLabsWriter? Report { get; set; }
    public static AdoClient? AdoClient { get; set; }
    public static AdoTestResultPublisher? AdoPublisher { get; set; }
    public static AdoBugService? AdoBugs { get; set; }
}
