using Framework.Core.Logging;
using Framework.Core.Model;

namespace Framework.Core.AzureDevOps;

/// <summary>
/// After the run: publishes the FINAL attempt of every scenario to ADO and files bugs only for scenarios that
/// still failed after all retries. Scenarios that passed on a retry are published as Passed with a "flaky" comment.
/// </summary>
public static class AdoRunFinalizer
{
    public static async Task PublishAsync(IReadOnlyList<ScenarioGroup> groups, AdoTestResultPublisher? publisher,
        AdoBugService? bugs, int maxParallel = 4)
    {
        if (publisher is null && bugs is null) return;
        using var gate = new SemaphoreSlim(maxParallel);

        await Task.WhenAll(groups.Select(async group =>
        {
            await gate.WaitAsync();
            try
            {
                var final = group.Final;
                if (final.Status == OutcomeStatus.Failed && bugs is not null)
                {
                    try
                    {
                        if (await bugs.ReportFailureAsync(final) is { } bugId) final.ExtraMeta["bug"] = bugId.ToString();
                    }
                    catch (Exception ex) { Log.Error($"ADO bug creation for '{final.FullTitle}' failed", ex); }
                }

                if (publisher is not null && final.TestCaseId is not null)
                {
                    var note = group.Attempts.Count > 1
                        ? $"{(group.IsFlaky ? "Flaky: passed" : "Result")} on attempt {group.Attempts.Count} of {group.Attempts.Count}."
                        : null;
                    try { await publisher.PublishAsync(final, note); }
                    catch (Exception ex) { Log.Error($"Publishing test case {final.TestCaseId} to ADO failed", ex); }
                }
            }
            finally
            {
                gate.Release();
            }
        }));
    }
}
