namespace Framework.Core.Utils;

/// <summary>Unique, parallel-safe test data (names, ids, emails) so concurrent scenarios never collide.</summary>
public static class TestDataGenerator
{
    private static int _counter;

    /// <summary>e.g. "AUTO_1204_153012_7" – prefix, date, time and a per-run counter.</summary>
    public static string UniqueName(string prefix = "AUTO") =>
        $"{prefix}_{DateTime.Now:MMdd_HHmmss}_{Interlocked.Increment(ref _counter)}";

    public static string UniqueDigits(int length = 10)
    {
        var digits = (DateTime.UtcNow.Ticks.ToString() + Interlocked.Increment(ref _counter)).TakeLast(length);
        return new string(digits.ToArray()).PadLeft(length, '1');
    }

    public static string UniqueEmail(string domain = "example.com") => $"{UniqueName("qa").ToLowerInvariant()}@{domain}";

    public static string RandomPassword(int length = 12)
    {
        const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789!@#$";
        return new string(Enumerable.Range(0, length).Select(_ => chars[Random.Shared.Next(chars.Length)]).ToArray());
    }
}
