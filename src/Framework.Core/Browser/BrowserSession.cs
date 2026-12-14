using Framework.Core.Config;
using Framework.Core.Logging;
using Framework.Core.Model;
using Microsoft.Playwright;

namespace Framework.Core.Browser;

/// <summary>One scenario's browser context and page, plus its screenshot and trace evidence.</summary>
public sealed class BrowserSession : IScenarioSession
{
    private readonly BrowserPool _pool;
    private readonly PooledBrowser _browser;
    private readonly FrameworkSettings _settings;
    private readonly string _artifactDir;
    private bool _tracing;
    private int _screenshotIndex;

    public IBrowserContext Context { get; }
    public IPage Page { get; }
    public string Platform => _pool.BrowserName;

    /// <summary>Files produced for this scenario (screenshots, trace), in the order they were taken.</summary>
    public List<Artifact> Artifacts { get; } = new();

    private BrowserSession(BrowserPool pool, PooledBrowser browser, FrameworkSettings settings,
        IBrowserContext context, IPage page, string artifactDir)
    {
        _pool = pool;
        _browser = browser;
        _settings = settings;
        Context = context;
        Page = page;
        _artifactDir = artifactDir;
    }

    public static async Task<BrowserSession> StartAsync(BrowserPool pool, FrameworkSettings settings, string scenarioName)
    {
        var browser = await pool.RentAsync();
        var context = await browser.Browser.NewContextAsync(new BrowserNewContextOptions
        {
            BaseURL = settings.App.BaseUrl,
            ViewportSize = new ViewportSize { Width = settings.Browser.ViewportWidth, Height = settings.Browser.ViewportHeight },
            IgnoreHTTPSErrors = settings.Browser.IgnoreHttpsErrors,
            Locale = settings.Browser.Locale,
        });
        context.SetDefaultTimeout(settings.Timeouts.DefaultMs);
        context.SetDefaultNavigationTimeout(settings.Timeouts.NavigationMs);

        var artifactDir = PathResolver.NewArtifactDir(settings, scenarioName);

        var page = await context.NewPageAsync();
        var session = new BrowserSession(pool, browser, settings, context, page, artifactDir);

        if (settings.Evidence.Trace != CaptureMode.Never)
        {
            await context.Tracing.StartAsync(new TracingStartOptions
            {
                Title = scenarioName, Screenshots = true, Snapshots = true, Sources = false,
            });
            session._tracing = true;
        }

        return session;
    }

    /// <summary>Takes a screenshot, saves it under the scenario's artifact folder and records it.</summary>
    public async Task<Artifact?> CaptureScreenshotAsync(string label)
    {
        if (Page.IsClosed) return null;
        try
        {
            Directory.CreateDirectory(_artifactDir);
            var index = Interlocked.Increment(ref _screenshotIndex);
            var path = Path.Combine(_artifactDir, $"{index:D2}_{PathResolver.SafeFileName(label, 50)}.png");
            await Page.ScreenshotAsync(new PageScreenshotOptions
            {
                Path = path, FullPage = _settings.Evidence.FullPage, Timeout = 15_000,
            });
            var artifact = new Artifact(label, path, "image/png");
            Artifacts.Add(artifact);
            return artifact;
        }
        catch (Exception ex)
        {
            Log.Warn($"Screenshot '{label}' failed: {ex.Message}");
            return null;
        }
    }

    public Task FinishAsync(bool failed) => StopTracingAsync(failed);

    /// <summary>Stops tracing; keeps the trace file only when the Trace mode asks for it.</summary>
    public async Task StopTracingAsync(bool failed)
    {
        if (!_tracing) return;
        _tracing = false;
        var keep = _settings.Evidence.Trace == CaptureMode.Always || (_settings.Evidence.Trace == CaptureMode.OnFailure && failed);
        try
        {
            if (keep)
            {
                Directory.CreateDirectory(_artifactDir);
                var path = Path.Combine(_artifactDir, "trace.zip");
                await Context.Tracing.StopAsync(new TracingStopOptions { Path = path });
                Artifacts.Add(new Artifact("trace", path, "application/zip"));
            }
            else
            {
                await Context.Tracing.StopAsync();
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Stopping the trace failed: {ex.Message}");
        }
    }

    public async ValueTask DisposeAsync()
    {
        try { await Context.CloseAsync(); }
        catch (Exception ex) { Log.Warn($"Closing the browser context failed: {ex.Message}"); }
        _pool.Return(_browser);
    }
}

public sealed record Artifact(string Name, string Path, string ContentType);
