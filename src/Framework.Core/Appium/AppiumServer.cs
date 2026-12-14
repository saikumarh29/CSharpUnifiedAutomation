using System.Diagnostics;
using Framework.Core.Config;
using Framework.Core.Logging;

namespace Framework.Core.Appium;

/// <summary>
/// The Appium server for the run. Uses one that already answers on Appium:ServerUrl (local, grid or cloud);
/// otherwise, with Appium:AutoStart, starts the project's own server (node_modules/appium) and stops it after the run.
/// Started lazily: a run without @mobile/@desktop scenarios never starts it.
/// </summary>
public sealed class AppiumServer : IAsyncDisposable
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(5) };
    private readonly AppiumSettings _settings;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private Process? _process;
    private bool _ready;

    public AppiumServer(AppiumSettings settings) => _settings = settings;

    public Uri Url => new(_settings.ServerUrl.TrimEnd('/') + "/");

    public async Task EnsureRunningAsync()
    {
        if (_ready) return;
        await _lock.WaitAsync();
        try
        {
            if (_ready) return;
            if (await IsUpAsync())
            {
                Log.Info($"Using the Appium server at {Url}");
                _ready = true;
                return;
            }

            if (!_settings.AutoStart)
                throw new InvalidOperationException(
                    $"No Appium server answers at {Url}. Start one (npx appium) or set Appium:AutoStart=true.");

            Start();
            var deadline = DateTime.UtcNow.AddSeconds(_settings.ServerStartTimeoutSec);
            while (DateTime.UtcNow < deadline)
            {
                if (_process is { HasExited: true })
                    throw new InvalidOperationException(
                        $"The Appium server exited with code {_process.ExitCode}. See {LogFile}. Did you run 'npm install'?");
                if (await IsUpAsync()) { _ready = true; Log.Info($"Appium server ready at {Url}"); return; }
                await Task.Delay(500);
            }
            throw new TimeoutException($"The Appium server did not start within {_settings.ServerStartTimeoutSec}s. See {LogFile}.");
        }
        finally
        {
            _lock.Release();
        }
    }

    private static string LogFile => PathResolver.Resolve("TestResults/appium.log");

    private void Start()
    {
        var entry = Path.Combine(PathResolver.RepoRoot, "node_modules", "appium", "index.js");
        if (!File.Exists(entry))
            throw new InvalidOperationException($"Appium is not installed ({entry} not found). Run 'npm install' in {PathResolver.RepoRoot}.");

        Directory.CreateDirectory(Path.GetDirectoryName(LogFile)!);
        var port = Url.Port;
        var info = new ProcessStartInfo("node")
        {
            WorkingDirectory = PathResolver.RepoRoot,   // drivers are installed in the project (package.json)
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var arg in new[] { entry, "server", "--address", Url.Host, "--port", port.ToString(), "--log", LogFile, "--log-level", "info", "--log-no-colors" })
            info.ArgumentList.Add(arg);

        Log.Info($"Starting the Appium server on port {port} (log: {LogFile})");
        _process = Process.Start(info) ?? throw new InvalidOperationException("Could not start node.");
        // Drain output so the pipes never block the server.
        _process.OutputDataReceived += (_, _) => { };
        _process.ErrorDataReceived += (_, _) => { };
        _process.BeginOutputReadLine();
        _process.BeginErrorReadLine();
    }

    private async Task<bool> IsUpAsync()
    {
        try
        {
            using var response = await Http.GetAsync(new Uri(Url, "status"));
            return response.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    public ValueTask DisposeAsync()
    {
        if (_process is { HasExited: false })
        {
            Log.Info("Stopping the Appium server");
            try { _process.Kill(entireProcessTree: true); }
            catch (Exception ex) { Log.Warn($"Stopping the Appium server failed: {ex.Message}"); }
        }
        _process?.Dispose();
        return ValueTask.CompletedTask;
    }
}
