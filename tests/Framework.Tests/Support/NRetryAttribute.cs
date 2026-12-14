using System.Text.RegularExpressions;
using Framework.Core.Config;
using Framework.Core.Logging;
using NUnit.Framework;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;
using NUnit.Framework.Internal.Commands;

// The NUnitRetry Reqnroll plugin puts [NUnitRetry.NRetry(n)] on every generated scenario (reqnroll.json → applyGlobally).
// Its own runtime attribute fixes n at build time, so the package's runtime library is excluded (Framework.Tests.csproj)
// and this class takes its place: the number of attempts is read from CONFIG when the scenario runs.
namespace NUnitRetry;

/// <summary>
/// Retries a failed scenario (any failure: assertion, timeout, exception) up to the configured number of attempts:
/// <list type="number">
///   <item>a @Retry(n) tag on the scenario, then on the feature;</item>
///   <item>otherwise Execution:RetryAttempts from config (appsettings.env, the environment file, AF_Execution__RetryAttempts, .env).</item>
/// </list>
/// Skipped (ignored) scenarios are never retried. Each attempt is a fresh run of the scenario (new browser context, new evidence).
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class NRetryAttribute : NUnitAttribute, IRepeatTest
{
    private static readonly Regex RetryTag = new(@"^@?Retry\((\d+)\)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <param name="generatedAttempts">Value written by the generator; ignored, the count comes from tags or config.</param>
    public NRetryAttribute(int generatedAttempts) { }

    public TestCommand Wrap(TestCommand command) => new RetryCommand(command);

    internal static int AttemptsFor(ITest test)
    {
        for (var node = test; node is not null; node = node.Parent)
        {
            // ContainsKey first: PropertyBag's indexer ADDS a missing key, and parallel workers share the parent
            // suites, so reading through the indexer would write to a non-thread-safe dictionary.
            if (!node.Properties.ContainsKey(PropertyNames.Category)) continue;
            foreach (var category in node.Properties[PropertyNames.Category].OfType<string>())
            {
                var match = RetryTag.Match(category);
                if (match.Success) return Math.Max(1, int.Parse(match.Groups[1].Value));
            }
        }
        var settings = ConfigManager.IsLoaded ? ConfigManager.Settings : ConfigManager.Load();
        return Math.Max(1, settings.Execution.RetryAttempts);
    }

    private sealed class RetryCommand(TestCommand inner) : DelegatingTestCommand(inner)
    {
        public override TestResult Execute(TestExecutionContext context)
        {
            var attempts = AttemptsFor(context.CurrentTest);
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    context.CurrentResult = innerCommand.Execute(context);
                }
                catch (Exception ex)
                {
                    context.CurrentResult ??= context.CurrentTest.MakeTestResult();
                    context.CurrentResult.RecordException(ex);
                }

                var result = context.CurrentResult;
                if (result.ResultState.Status != TestStatus.Failed || attempt >= attempts)
                    return result;

                // New result first: the failed attempt's output is discarded, so the note goes into the next attempt's.
                context.CurrentResult = context.CurrentTest.MakeTestResult();
                context.CurrentRepeatCount++;
                Log.Warn($"[Retry] '{context.CurrentTest.Name}' attempt {attempt}/{attempts} failed, retrying... " +
                         $"Reason: {FirstLine(result.Message)}");
            }
        }

        private static string FirstLine(string? message) =>
            string.IsNullOrEmpty(message) ? "" : message.Split('\n')[0].Trim();
    }
}
