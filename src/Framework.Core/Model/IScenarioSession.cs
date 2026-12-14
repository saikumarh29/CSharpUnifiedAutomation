using Framework.Core.Browser;

namespace Framework.Core.Model;

/// <summary>
/// What a scenario runs against (browser, Appium app or REST API) and the evidence it produces.
/// ScenarioHooks works only through this, so every kind of test gets the same screenshots, report and ADO handling.
/// </summary>
public interface IScenarioSession : IAsyncDisposable
{
    /// <summary>Report project / platform name: chromium, android, windows, api ...</summary>
    string Platform { get; }

    /// <summary>Files produced for this scenario, in the order they were taken.</summary>
    List<Artifact> Artifacts { get; }

    /// <summary>Saves a screenshot; returns null where there is no screen (API).</summary>
    Task<Artifact?> CaptureScreenshotAsync(string label);

    /// <summary>Called once at the end of the scenario, before disposal: traces, logs, page source.</summary>
    Task FinishAsync(bool failed);
}
