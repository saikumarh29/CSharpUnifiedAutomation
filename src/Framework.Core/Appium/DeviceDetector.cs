using System.Diagnostics;
using Framework.Core.Config;
using Framework.Core.Logging;

namespace Framework.Core.Appium;

/// <summary>
/// Decides whether @mobile scenarios can run, so nobody has to switch them on or off by hand:
/// <list type="bullet">
///   <item>Appium__ServerUrl points at a remote grid or device cloud (not this machine) → yes, the cloud provides the device;</item>
///   <item>Android profile → yes when "adb devices" lists a connected phone or a started emulator;</item>
///   <item>iOS profile → yes on a Mac with a booted simulator.</item>
/// </list>
/// Checked once per run.
/// </summary>
public static class DeviceDetector
{
    private static readonly object Gate = new();
    private static string? _cachedReason;
    private static bool _checked;

    /// <summary>Null when a device is available; otherwise why the mobile scenarios are skipped.</summary>
    public static string? MobileUnavailableReason(AppiumSettings appium)
    {
        lock (Gate)
        {
            if (_checked) return _cachedReason;
            _cachedReason = Check(appium);
            _checked = true;
            Log.Info(_cachedReason is null ? "Mobile: device found, @mobile scenarios will run." : $"Mobile: {_cachedReason}");
            return _cachedReason;
        }
    }

    private static string? Check(AppiumSettings appium)
    {
        if (!IsLocal(appium.ServerUrl)) return null;   // device cloud / grid

        var platform = appium.Profiles.GetValueOrDefault(appium.MobileProfile)?.GetValueOrDefault("platformName") ?? "Android";
        if (platform.Equals("iOS", StringComparison.OrdinalIgnoreCase))
        {
            if (!OperatingSystem.IsMacOS()) return "No iOS simulator: iOS tests need a Mac (or a device cloud in Appium__ServerUrl).";
            var booted = Run("xcrun", "simctl list devices booted");
            return booted is not null && booted.Contains("Booted") ? null
                : "No iOS simulator is running: start one in Xcode, then run the tests again.";
        }

        var adb = FindAdb();
        if (adb is null)
            return "Android SDK (adb) not found: install Android Studio or set ANDROID_HOME. See apps/README.md.";
        var devices = Run(adb, "devices") ?? "";
        var connected = devices.Split('\n').Skip(1).Any(l => l.TrimEnd().EndsWith("\tdevice", StringComparison.Ordinal));
        return connected ? null
            : "No Android emulator or phone is connected: start the emulator (scripts\\start-android-emulator.ps1), then run the tests again.";
    }

    private static bool IsLocal(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        (uri.IsLoopback || uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase));

    private static string? FindAdb()
    {
        var exe = OperatingSystem.IsWindows() ? "adb.exe" : "adb";
        var roots = new[]
        {
            Environment.GetEnvironmentVariable("ANDROID_HOME"),
            Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT"),
            OperatingSystem.IsWindows()
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Android", "Sdk")
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), OperatingSystem.IsMacOS() ? "Library/Android/sdk" : "Android/Sdk"),
        };
        foreach (var root in roots.Where(r => !string.IsNullOrWhiteSpace(r)))
        {
            var path = Path.Combine(root!, "platform-tools", exe);
            if (File.Exists(path)) return path;
        }
        // On PATH?
        return (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
            .Select(d => Path.Combine(d.Trim(), exe)).FirstOrDefault(File.Exists);
    }

    private static string? Run(string file, string args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(file, args)
            {
                RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
            });
            if (p is null) return null;
            var output = p.StandardOutput.ReadToEndAsync();
            if (!p.WaitForExit(15000)) { try { p.Kill(); } catch { /* ignore */ } return null; }
            return output.Result;
        }
        catch (Exception ex)
        {
            Log.Warn($"Could not run {Path.GetFileName(file)} {args}: {ex.Message}");
            return null;
        }
    }
}
