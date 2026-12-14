using System.Collections.Concurrent;
using Framework.Core.Config;
using Framework.Core.Logging;
using Microsoft.Playwright;

namespace Framework.Core.Browser;

/// <summary>
/// Hands out launched browsers to scenarios. A browser is used by one scenario at a time and returned afterwards,
/// so the pool grows to the number of parallel workers and every scenario stays isolated (own context + page)
/// without paying a browser launch per scenario. Playwright objects are never shared between concurrent scenarios.
/// </summary>
public sealed class BrowserPool : IAsyncDisposable
{
    private readonly BrowserSettings _settings;
    private readonly ConcurrentBag<PooledBrowser> _idle = new();
    private readonly ConcurrentBag<PooledBrowser> _all = new();

    public BrowserPool(BrowserSettings settings) => _settings = settings;

    public string BrowserName => string.IsNullOrEmpty(_settings.Channel) ? _settings.Name : _settings.Channel;

    public async Task<PooledBrowser> RentAsync()
    {
        while (_idle.TryTake(out var pooled))
        {
            if (pooled.Browser.IsConnected) return pooled;
            await pooled.DisposeAsync();
        }

        var created = await LaunchAsync();
        _all.Add(created);
        return created;
    }

    public void Return(PooledBrowser pooled)
    {
        if (pooled.Browser.IsConnected) _idle.Add(pooled);
    }

    private async Task<PooledBrowser> LaunchAsync()
    {
        var playwright = await Playwright.CreateAsync();
        var type = _settings.Name.ToLowerInvariant() switch
        {
            "chromium" or "chrome" or "edge" => playwright.Chromium,
            "firefox" => playwright.Firefox,
            "webkit" => playwright.Webkit,
            var other => throw new ConfigurationException($"Unknown Browser:Name '{other}'. Use chromium, firefox or webkit."),
        };

        var options = new BrowserTypeLaunchOptions
        {
            Headless = _settings.Headless,
            SlowMo = _settings.SlowMoMs,
            Args = _settings.Args,
        };
        if (!string.IsNullOrWhiteSpace(_settings.Channel)) options.Channel = _settings.Channel;

        var browser = await type.LaunchAsync(options);
        Log.Info($"Launched {BrowserName} {browser.Version} (headless={_settings.Headless})");
        return new PooledBrowser(playwright, browser);
    }

    /// <summary>Installs the configured browser if it is missing (no-op when already installed).</summary>
    public static void EnsureInstalled(BrowserSettings settings)
    {
        var target = !string.IsNullOrWhiteSpace(settings.Channel) ? settings.Channel : settings.Name.ToLowerInvariant();
        Log.Info($"Checking Playwright browser install: {target}");
        var exitCode = Microsoft.Playwright.Program.Main(new[] { "install", target });
        if (exitCode != 0) Log.Warn($"'playwright install {target}' exited with code {exitCode}.");
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var pooled in _all) await pooled.DisposeAsync();
    }
}

public sealed class PooledBrowser(IPlaywright playwright, IBrowser browser) : IAsyncDisposable
{
    public IPlaywright Playwright { get; } = playwright;
    public IBrowser Browser { get; } = browser;

    public async ValueTask DisposeAsync()
    {
        try { await Browser.CloseAsync(); } catch { /* already closed */ }
        Playwright.Dispose();
    }
}
