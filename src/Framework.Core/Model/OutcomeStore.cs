using System.Collections.Concurrent;

namespace Framework.Core.Model;

/// <summary>
/// Collects every scenario attempt of the run (thread-safe). With retries (@Retry(n)) a scenario has several
/// attempts; they are grouped by <see cref="ScenarioOutcome.Key"/> so ADO and the report act on the final attempt only.
/// </summary>
public sealed class OutcomeStore
{
    private readonly ConcurrentDictionary<string, List<ScenarioOutcome>> _byKey = new();

    /// <summary>Adds an attempt and returns its number (1 = first run, 2 = first retry...).</summary>
    public int Add(ScenarioOutcome outcome)
    {
        var attempts = _byKey.GetOrAdd(outcome.Key, _ => new List<ScenarioOutcome>());
        lock (attempts)
        {
            attempts.Add(outcome);
            outcome.Attempt = attempts.Count;
            return outcome.Attempt;
        }
    }

    public IReadOnlyList<ScenarioGroup> Groups() =>
        _byKey.Values
            .Select(list => { lock (list) return new ScenarioGroup(list.OrderBy(o => o.StartTime).ToList()); })
            .OrderBy(g => g.Attempts[0].StartTime)
            .ToList();

    public IEnumerable<ScenarioOutcome> AllAttempts => _byKey.Values.SelectMany(l => { lock (l) return l.ToList(); });
}

/// <summary>All attempts of one scenario, oldest first.</summary>
public sealed record ScenarioGroup(IReadOnlyList<ScenarioOutcome> Attempts)
{
    public ScenarioOutcome Final => Attempts[^1];
    public string Key => Final.Key;

    /// <summary>Failed at least once, then passed on a retry.</summary>
    public bool IsFlaky => Final.Status == OutcomeStatus.Passed && Attempts.Any(a => a.Status == OutcomeStatus.Failed);
}
