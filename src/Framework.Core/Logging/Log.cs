namespace Framework.Core.Logging;

/// <summary>Minimal thread-safe console logger. NUnit captures console output per test, so lines appear next to the right scenario.</summary>
public static class Log
{
    private static readonly object Gate = new();

    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);
    public static void Error(string message, Exception? ex = null) =>
        Write("ERROR", ex is null ? message : $"{message}: {ex.GetType().Name}: {ex.Message}");

    private static void Write(string level, string message)
    {
        lock (Gate)
        {
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] [{level}] [T{Environment.CurrentManagedThreadId}] {message}");
        }
    }
}
