using Framework.Core.Appium;
using Framework.Core.Config;
using NUnit.Framework;

namespace Framework.Core.Tests;

public class AppiumOptionsTests
{
    private static FrameworkSettings With(Dictionary<string, string> caps) => new()
    {
        Environment = "demo",
        Appium = new AppiumSettings { Profiles = new(StringComparer.OrdinalIgnoreCase) { ["p"] = caps } },
    };

    [Test]
    public void Profile_becomes_w3c_capabilities_with_appium_prefix_and_typed_values()
    {
        var options = AppiumSession.BuildOptions(With(new()
        {
            ["platformName"] = "Windows", ["automationName"] = "NovaWindows",
            ["app"] = "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App",
            ["newCommandTimeout"] = "300", ["autoGrantPermissions"] = "true", ["udid"] = "emulator-5554",
        }), "p");

        var caps = options.ToDictionary();
        Assert.That(caps["platformName"], Is.EqualTo("Windows"));
        Assert.That(caps["appium:automationName"], Is.EqualTo("NovaWindows"));
        Assert.That(caps["appium:app"], Is.EqualTo("Microsoft.WindowsCalculator_8wekyb3d8bbwe!App"), "app ids are not treated as paths");
        Assert.That(caps["appium:newCommandTimeout"], Is.EqualTo(300L));
        Assert.That(caps["appium:autoGrantPermissions"], Is.EqualTo(true));
        Assert.That(caps["appium:udid"], Is.EqualTo("emulator-5554"));
    }

    [Test]
    public void Missing_app_file_and_unknown_profile_fail_with_a_clear_message()
    {
        var missing = Assert.Throws<ConfigurationException>(() => AppiumSession.BuildOptions(
            With(new() { ["platformName"] = "Android", ["app"] = "apps/not-there.apk" }), "p"));
        Assert.That(missing!.Message, Does.Contain("apps/not-there.apk").And.Contain("apps/README.md"));

        var unknown = Assert.Throws<ConfigurationException>(() => AppiumSession.BuildOptions(With(new()), "android"));
        Assert.That(unknown!.Message, Does.Contain("Appium profile 'android' is not configured"));
    }
}
