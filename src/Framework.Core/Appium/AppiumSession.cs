using System.Globalization;
using Framework.Core.Browser;
using Framework.Core.Config;
using Framework.Core.Logging;
using Framework.Core.Model;
using OpenQA.Selenium;
using OpenQA.Selenium.Appium;
using OpenQA.Selenium.Appium.Android;
using OpenQA.Selenium.Appium.iOS;
using OpenQA.Selenium.Appium.Mac;
using OpenQA.Selenium.Appium.Windows;

namespace Framework.Core.Appium;

/// <summary>One scenario's Appium driver session (mobile or desktop app), plus its screenshots and page source.</summary>
public sealed class AppiumSession : IScenarioSession
{
    private readonly FrameworkSettings _settings;
    private readonly string _artifactDir;
    private int _screenshotIndex;

    public AppiumDriver Driver { get; }
    public string Platform { get; }
    public List<Artifact> Artifacts { get; } = new();

    private AppiumSession(AppiumDriver driver, string profile, FrameworkSettings settings, string artifactDir)
    {
        Driver = driver;
        Platform = profile;
        _settings = settings;
        _artifactDir = artifactDir;
    }

    public static async Task<AppiumSession> StartAsync(AppiumServer server, FrameworkSettings settings, string profile, string scenarioName)
    {
        await server.EnsureRunningAsync();
        var options = BuildOptions(settings, profile);
        var platform = (options.PlatformName ?? "").ToLowerInvariant();
        var timeout = TimeSpan.FromSeconds(settings.Appium.CommandTimeoutSec);
        Log.Info($"Starting Appium session '{profile}' ({options.PlatformName}, {options.AutomationName})");

        // Creating the session blocks while the app installs/launches: keep it off the test thread's sync context.
        var driver = await Task.Run<AppiumDriver>(() => platform switch
        {
            "android" => new AndroidDriver(server.Url, options, timeout),
            "ios" => new IOSDriver(server.Url, options, timeout),
            "windows" => new WincoreDriver(server.Url, options, timeout),
            "mac" => new MacDriver(server.Url, options, timeout),
            _ => throw new ConfigurationException(
                $"Appium profile '{profile}': platformName '{options.PlatformName}' is not supported (Android, iOS, Windows, Mac)."),
        });
        driver.Manage().Timeouts().ImplicitWait = TimeSpan.Zero;   // AppActions waits explicitly
        return new AppiumSession(driver, profile, settings, PathResolver.NewArtifactDir(settings, scenarioName));
    }

    /// <summary>Turns the Appium__Profiles__&lt;profile&gt;__* config into W3C capabilities ("appium:" prefix, typed values, app path).</summary>
    public static AppiumOptions BuildOptions(FrameworkSettings settings, string profile)
    {
        if (!settings.Appium.Profiles.TryGetValue(profile, out var caps) || caps.Count == 0)
            throw new ConfigurationException(
                $"Appium profile '{profile}' is not configured. Add Appium__Profiles__{profile}__platformName=... (and its other " +
                $"capabilities) to Config/appsettings.env or Config/environments/{settings.Environment}.env.");

        var options = new AppiumOptions();
        foreach (var (key, raw) in caps)
        {
            if (string.IsNullOrEmpty(raw)) continue;
            switch (key)
            {
                case "platformName": options.PlatformName = raw; break;
                case "automationName": options.AutomationName = raw; break;
                case "deviceName": options.DeviceName = raw; break;
                case "platformVersion": options.PlatformVersion = raw; break;
                case "app": options.App = ResolveApp(raw); break;
                default: options.AddAdditionalAppiumOption(key, Typed(raw)); break;
            }
        }
        if (string.IsNullOrEmpty(options.PlatformName))
            throw new ConfigurationException($"Appium profile '{profile}' has no platformName.");
        // Idle time before Appium ends the session (its own default, 60 s, is short when a test waits or is debugged).
        if (!caps.ContainsKey("newCommandTimeout"))
            options.AddAdditionalAppiumOption("newCommandTimeout", 300L);
        return options;
    }

    /// <summary>A relative path to an existing file (apps/my.apk) becomes absolute; app ids and URLs stay as they are.</summary>
    private static string ResolveApp(string app)
    {
        if (app.Contains("://") || Path.IsPathRooted(app) || !(app.Contains('/') || app.Contains('\\'))) return app;
        var full = PathResolver.Resolve(app);
        if (!File.Exists(full) && !Directory.Exists(full))
            throw new ConfigurationException($"App file '{app}' not found ({full}). See apps/README.md for how to get the sample apps.");
        return full;
    }

    private static object Typed(string raw) =>
        bool.TryParse(raw, out var b) ? b
        : long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n
        : raw;

    public Task<Artifact?> CaptureScreenshotAsync(string label)
    {
        try
        {
            Directory.CreateDirectory(_artifactDir);
            var index = Interlocked.Increment(ref _screenshotIndex);
            var path = Path.Combine(_artifactDir, $"{index:D2}_{PathResolver.SafeFileName(label, 50)}.png");
            Driver.GetScreenshot().SaveAsFile(path);
            var artifact = new Artifact(label, path, "image/png");
            Artifacts.Add(artifact);
            return Task.FromResult<Artifact?>(artifact);
        }
        catch (Exception ex)
        {
            Log.Warn($"Screenshot '{label}' failed: {ex.Message}");
            return Task.FromResult<Artifact?>(null);
        }
    }

    /// <summary>On failure also saves the app's element tree, which shows the locators that were available.</summary>
    public Task FinishAsync(bool failed)
    {
        if (!failed) return Task.CompletedTask;
        try
        {
            Directory.CreateDirectory(_artifactDir);
            var path = Path.Combine(_artifactDir, "page-source.xml");
            File.WriteAllText(path, Driver.PageSource);
            Artifacts.Add(new Artifact("Page source (element tree)", path, "text/xml"));
        }
        catch (Exception ex)
        {
            Log.Warn($"Saving the page source failed: {ex.Message}");
        }
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        try { Driver.Quit(); }
        catch (Exception ex) { Log.Warn($"Closing the Appium session failed: {ex.Message}"); }
        Driver.Dispose();
        return ValueTask.CompletedTask;
    }
}
