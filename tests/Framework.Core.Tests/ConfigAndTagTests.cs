using Framework.Core.Config;
using Framework.Core.Model;
using NUnit.Framework;

namespace Framework.Core.Tests;

[NonParallelizable] // touches process environment variables
public class ConfigAndTagTests
{
    private string _dir = null!;
    private Dictionary<string, string?> _savedEnv = new();

    [SetUp]
    public void SetUp()
    {
        // Isolate from the caller's shell: AF_* and TEST_ENV variables would (correctly) override the files under test.
        _savedEnv = Environment.GetEnvironmentVariables().Keys.Cast<string>()
            .Where(k => k.StartsWith(ConfigManager.EnvVarPrefix, StringComparison.OrdinalIgnoreCase) || k == "TEST_ENV")
            .ToDictionary(k => k, Environment.GetEnvironmentVariable);
        foreach (var key in _savedEnv.Keys) Environment.SetEnvironmentVariable(key, null);

        _dir = Path.Combine(Path.GetTempPath(), "af-config-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_dir, "environments"));
        File.WriteAllText(Path.Combine(_dir, "appsettings.json"),
            """{ "Environment": "qa", "Browser": { "Headless": true }, "Reporting": { "Dimensions": ["priority","owner"] } }""");
        File.WriteAllText(Path.Combine(_dir, "environments", "appsettings.qa.json"),
            """{ "App": { "BaseUrl": "https://qa.example" }, "Users": { "admin": { "Username": "admin@QA" } }, "Parameters": { "Store": "1001" } }""");
        File.WriteAllText(Path.Combine(_dir, "environments", "appsettings.dev.json"),
            """{ "App": { "BaseUrl": "https://dev.example" }, "Parameters": { "Store": "2002" } }""");
        File.WriteAllText(Path.Combine(_dir, "secrets.qa.local.json"), """{ "Users": { "admin": { "Password": "s3cret" } } }""");
    }

    [TearDown]
    public void TearDown()
    {
        Environment.SetEnvironmentVariable("TEST_ENV", null);
        Environment.SetEnvironmentVariable("AF_Browser__Headless", null);
        foreach (var (key, value) in _savedEnv) Environment.SetEnvironmentVariable(key, value);
        Directory.Delete(_dir, true);
    }

    [Test]
    public void Environment_file_and_secrets_layer_over_base_settings()
    {
        var s = ConfigManager.Build(_dir);
        Assert.That(s.Environment, Is.EqualTo("qa"));
        Assert.That(s.App.BaseUrl, Is.EqualTo("https://qa.example"));
        Assert.That(s.User("admin").Password, Is.EqualTo("s3cret"));
        Assert.That(s.Parameter("Store"), Is.EqualTo("1001"));
        Assert.That(s.Reporting.EffectiveDimensions, Is.EqualTo(new[] { "priority", "owner" }), "arrays replace, not append");
    }

    [Test]
    public void TEST_ENV_switches_environment_and_AF_variables_override_any_key()
    {
        Environment.SetEnvironmentVariable("TEST_ENV", "dev");
        Environment.SetEnvironmentVariable("AF_Browser__Headless", "false");
        var s = ConfigManager.Build(_dir);
        Assert.That(s.Environment, Is.EqualTo("dev"));
        Assert.That(s.App.BaseUrl, Is.EqualTo("https://dev.example"));
        Assert.That(s.Parameter("Store"), Is.EqualTo("2002"));
        Assert.That(s.Browser.Headless, Is.False);
    }

    [Test]
    public void Runsettings_overrides_win_and_unknown_environment_fails_with_the_known_list()
    {
        var s = ConfigManager.Build(_dir, new Dictionary<string, string?> { ["Parameters:Store"] = "9999" });
        Assert.That(s.Parameter("Store"), Is.EqualTo("9999"));

        Environment.SetEnvironmentVariable("TEST_ENV", "uat");
        var ex = Assert.Throws<ConfigurationException>(() => ConfigManager.Build(_dir));
        Assert.That(ex!.Message, Does.Contain("Known environments: dev, qa").Or.Contain("Known environments: qa, dev"));
    }

    [Test]
    public void Missing_password_or_parameter_gives_an_actionable_message()
    {
        Environment.SetEnvironmentVariable("TEST_ENV", "dev");
        var s = ConfigManager.Build(_dir);
        Assert.That(() => s.User("admin"), Throws.TypeOf<ConfigurationException>().With.Message.Contains("Users__admin__Username"));
        Assert.That(() => s.Parameter("Nope"), Throws.TypeOf<ConfigurationException>().With.Message.Contains("AF_Parameters__Nope"));
    }

    [TestCase(new[] { "@TC_123456" }, 123456)]
    [TestCase(new[] { "smoke", "TC123457" }, 123457)]
    [TestCase(new[] { "tc:12" }, 12)]
    [TestCase(new[] { "smoke" }, null)]
    public void Test_case_id_is_read_from_tags(string[] tags, int? expected) =>
        Assert.That(TagParser.TestCaseId(tags), Is.EqualTo(expected));

    [Test]
    public void Key_value_tags_become_report_dimensions_and_ado_priority()
    {
        var tags = new[] { "@priority:P2", "@owner:pos-qa", "@feature:login", "@smoke" };
        var meta = TagParser.KeyValues(tags, new[] { "priority", "owner", "feature" });
        Assert.That(meta["priority"], Is.EqualTo("P2"));
        Assert.That(meta["owner"], Is.EqualTo("pos-qa"));
        Assert.That(TagParser.AdoPriority(tags), Is.EqualTo(2));
        Assert.That(TagParser.AdoPriority(new[] { "@P0" }), Is.EqualTo(1), "P0 maps to ADO priority 1");
    }

    [Test]
    public void Dot_env_sets_missing_variables_and_never_overrides_the_shell()
    {
        var file = Path.Combine(_dir, ".env");
        File.WriteAllText(file, """
            # comment
            AF_DotEnvTest_A=plain
            export AF_DotEnvTest_B="quoted value"
            AF_DotEnvTest_C=7   # inline comment
            AF_DotEnvTest_D=    # empty
            AF_DotEnvTest_Shell=from-file
            """);
        Environment.SetEnvironmentVariable("AF_DotEnvTest_Shell", "from-shell");
        try
        {
            ConfigManager.LoadDotEnv(file, new HashSet<string>());

            Assert.That(Environment.GetEnvironmentVariable("AF_DotEnvTest_A"), Is.EqualTo("plain"));
            Assert.That(Environment.GetEnvironmentVariable("AF_DotEnvTest_B"), Is.EqualTo("quoted value"));
            Assert.That(Environment.GetEnvironmentVariable("AF_DotEnvTest_C"), Is.EqualTo("7"));
            Assert.That(Environment.GetEnvironmentVariable("AF_DotEnvTest_D"), Is.Null.Or.Empty);
            Assert.That(Environment.GetEnvironmentVariable("AF_DotEnvTest_Shell"), Is.EqualTo("from-shell"));
        }
        finally
        {
            foreach (var k in new[] { "A", "B", "C", "D", "Shell" }) Environment.SetEnvironmentVariable($"AF_DotEnvTest_{k}", null);
        }
    }

    [Test]
    public void Text_config_files_appsettings_env_and_environment_env_work_like_json()
    {
        var dir = Path.Combine(Path.GetTempPath(), "af-envcfg-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "environments"));
        try
        {
            File.WriteAllText(Path.Combine(dir, "appsettings.env"), """
                # shared settings
                Environment=uat
                Execution__RetryAttempts=3
                Browser__Headless=true
                Reporting__Dimensions=[priority, owner]
                Appium__Profiles__android__platformName=Android
                """);
            File.WriteAllText(Path.Combine(dir, "environments", "uat.env"), """
                App__BaseUrl=https://uat.example   # inline comment
                Users__admin__Username=admin@UAT
                Parameters__Welcome=Hello, world
                Execution__RetryAttempts=1
                """);
            File.WriteAllText(Path.Combine(dir, "environments", "uat.local.env"), "Users__admin__Password=\"p@ss # word\"");

            var s = ConfigManager.Build(dir);

            Assert.That(s.Environment, Is.EqualTo("uat"));
            Assert.That(s.App.BaseUrl, Is.EqualTo("https://uat.example"));
            Assert.That(s.Browser.Headless, Is.True);
            Assert.That(s.Execution.RetryAttempts, Is.EqualTo(1), "environment file overrides shared settings");
            Assert.That(s.User("admin").Password, Is.EqualTo("p@ss # word"), "local.env adds the secret; quotes keep ' #'");
            Assert.That(s.Parameter("Welcome"), Is.EqualTo("Hello, world"));
            Assert.That(s.Reporting.EffectiveDimensions, Is.EqualTo(new[] { "priority", "owner" }));
            Assert.That(s.Appium.Profiles["android"]["platformName"], Is.EqualTo("Android"));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
