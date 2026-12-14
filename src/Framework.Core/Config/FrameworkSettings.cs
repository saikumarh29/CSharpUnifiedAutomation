namespace Framework.Core.Config;

/// <summary>
/// Strongly typed view of the merged configuration
/// (appsettings.env → environments/{env}.env → {env}.local.env / secrets → .env / AF_ environment variables).
/// </summary>
public sealed class FrameworkSettings
{
    /// <summary>Active environment name, e.g. "demo". Chosen by TEST_ENV, AF_Environment or Environment in appsettings.env.</summary>
    public string Environment { get; set; } = "demo";

    public AppSettings App { get; set; } = new();
    public ExecutionSettings Execution { get; set; } = new();
    public BrowserSettings Browser { get; set; } = new();
    public TimeoutSettings Timeouts { get; set; } = new();
    public EvidenceSettings Evidence { get; set; } = new();
    public AzureDevOpsSettings AzureDevOps { get; set; } = new();
    public ReportingSettings Reporting { get; set; } = new();
    public AppiumSettings Appium { get; set; } = new();

    /// <summary>Named REST APIs, e.g. Apis["jsonplaceholder"]. Override the base URL per environment.</summary>
    public Dictionary<string, ApiSettings> Apis { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public ApiSettings Api(string name) =>
        Apis.TryGetValue(name, out var api) && !string.IsNullOrWhiteSpace(api.BaseUrl)
            ? api
            : throw new ConfigurationException(
                $"API '{name}' is not configured for environment '{Environment}'. " +
                $"Add Apis__{name}__BaseUrl=... to Config/environments/{Environment}.env.");

    /// <summary>Named users of the environment, e.g. Users["admin"]. Passwords belong in secrets, not in git.</summary>
    public Dictionary<string, UserCredentials> Users { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Free-form, environment-specific parameters (store id, DB id, feature flags...).</summary>
    public Dictionary<string, string> Parameters { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public UserCredentials User(string name)
    {
        if (!Users.TryGetValue(name, out var user) || string.IsNullOrWhiteSpace(user.Username))
            throw new ConfigurationException(
                $"User '{name}' is not configured for environment '{Environment}'. " +
                $"Add Users__{name}__Username=... to Config/environments/{Environment}.env.");

        if (string.IsNullOrEmpty(user.Password))
            throw new ConfigurationException(
                $"Password for user '{name}' is not set for environment '{Environment}'. " +
                $"Put Users__{name}__Password=... in Config/environments/{Environment}.local.env (git-ignored) or set AF_Users__{name}__Password.");

        return user;
    }

    /// <summary>Returns an environment parameter; throws with a helpful message when it is missing.</summary>
    public string Parameter(string key) =>
        Parameters.TryGetValue(key, out var value) && !string.IsNullOrEmpty(value)
            ? value
            : throw new ConfigurationException(
                $"Parameter '{key}' is not set for environment '{Environment}'. " +
                $"Add Parameters__{key}=... to Config/environments/{Environment}.env or set AF_Parameters__{key}.");

    public string? ParameterOrDefault(string key, string? fallback = null) =>
        Parameters.TryGetValue(key, out var value) && !string.IsNullOrEmpty(value) ? value : fallback;
}

/// <summary>Appium (mobile and desktop apps). One shared server, one driver session per scenario.</summary>
/// <summary>How the run executes: parallel workers and retry attempts.</summary>
public sealed class ExecutionSettings
{
    /// <summary>
    /// Parallel workers (scenarios at the same time). Read when the test project is BUILT (it becomes NUnit's
    /// LevelOfParallelism), from appsettings.env, AF_Execution__Workers or the .env file. 1 = one at a time.
    /// </summary>
    public int Workers { get; set; } = 4;

    /// <summary>
    /// Total attempts of a failing scenario (3 = first run + 2 retries; 1 = no retry). Read at run time, so it can also
    /// be set per environment file. A @Retry(n) tag on a feature or scenario overrides it.
    /// </summary>
    public int RetryAttempts { get; set; } = 3;
}

public sealed class AppiumSettings
{
    public string ServerUrl { get; set; } = "http://127.0.0.1:4723";
    /// <summary>Start the Appium server from node_modules when nothing answers on ServerUrl (stopped after the run).</summary>
    public bool AutoStart { get; set; } = true;
    public int ServerStartTimeoutSec { get; set; } = 60;
    /// <summary>HTTP timeout of one Appium command; starting a session (installing an app) can be slow.</summary>
    public int CommandTimeoutSec { get; set; } = 180;
    /// <summary>How long AppActions waits for an element or an assertion.</summary>
    public int ElementTimeoutMs { get; set; } = 15000;

    /// <summary>Profile used by @mobile scenarios (android | ios), overridable per environment.</summary>
    public string MobileProfile { get; set; } = "android";
    /// <summary>Profile used by @desktop scenarios.</summary>
    public string DesktopProfile { get; set; } = "windows";

    /// <summary>
    /// Capability sets by name. Keys are written WITHOUT the "appium:" prefix (config keys cannot hold ':');
    /// it is added automatically. "true"/"false" and whole numbers become booleans and numbers,
    /// and a relative "app" path is resolved from the repository root.
    /// </summary>
    public Dictionary<string, Dictionary<string, string>> Profiles { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class ApiSettings
{
    public string BaseUrl { get; set; } = "";
    public int TimeoutMs { get; set; } = 30000;
    /// <summary>Headers sent with every request to this API (put tokens in secrets.*.local.json).</summary>
    public Dictionary<string, string> Headers { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class AppSettings
{
    /// <summary>
    /// Which application this environment points at. Scenarios tagged @app:&lt;name&gt; run only when it matches
    /// (others are reported as skipped), so one run never sends one app's tests to another app.
    /// </summary>
    public string Name { get; set; } = "";
    public string BaseUrl { get; set; } = "";
}

public sealed class UserCredentials
{
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
}

public sealed class BrowserSettings
{
    /// <summary>chromium | firefox | webkit</summary>
    public string Name { get; set; } = "chromium";
    /// <summary>Optional branded channel for chromium: chrome | msedge</summary>
    public string Channel { get; set; } = "";
    public bool Headless { get; set; } = true;
    public int SlowMoMs { get; set; }
    public int ViewportWidth { get; set; } = 1500;
    public int ViewportHeight { get; set; } = 900;
    public bool IgnoreHttpsErrors { get; set; } = true;
    public string Locale { get; set; } = "en-GB";
    /// <summary>Run "playwright install" for the configured browser before the first test.</summary>
    public bool AutoInstall { get; set; } = true;
    public List<string> Args { get; set; } = new();
}

public sealed class TimeoutSettings
{
    public int DefaultMs { get; set; } = 30_000;
    public int NavigationMs { get; set; } = 60_000;
    public int ExpectMs { get; set; } = 15_000;
}

public enum CaptureMode
{
    Never,
    OnFailure,
    Always,
}

public sealed class EvidenceSettings
{
    /// <summary>Never | OnFailure | Always (Always = a screenshot after every step, plus one on failure).</summary>
    public CaptureMode Screenshot { get; set; } = CaptureMode.OnFailure;
    public bool FullPage { get; set; } = true;
    /// <summary>Playwright trace (.zip, open with https://trace.playwright.dev): Never | OnFailure | Always.</summary>
    public CaptureMode Trace { get; set; } = CaptureMode.OnFailure;
    /// <summary>Folder for screenshots and traces. Relative paths are resolved from the repository root.</summary>
    public string OutputDir { get; set; } = "TestResults/artifacts";
}

public enum AdoResultMode
{
    /// <summary>One ADO test run per execution, each scenario added as a result (keeps history, screenshots attached).</summary>
    TestRun,
    /// <summary>Only set the outcome of the test point (lighter, no run history).</summary>
    TestPoint,
}

public sealed class AzureDevOpsSettings
{
    /// <summary>Master switch: publish scenario outcomes to the test plan.</summary>
    public bool Enabled { get; set; }
    /// <summary>Create (or comment on an existing open) bug when a scenario fails.</summary>
    public bool BugCreationEnabled { get; set; }
    /// <summary>e.g. https://dev.azure.com/your-org or https://your-org.visualstudio.com</summary>
    public string OrganizationUrl { get; set; } = "";
    public string Project { get; set; } = "";
    /// <summary>Personal access token. Never commit it: use Config/environments/&lt;env&gt;.local.env, the root .env, or AF_AzureDevOps__Pat / SYSTEM_ACCESSTOKEN.</summary>
    public string Pat { get; set; } = "";
    public int TestPlanId { get; set; }
    public AdoResultMode ResultMode { get; set; } = AdoResultMode.TestRun;
    /// <summary>Name of the ADO test run. {env} and {date} are replaced.</summary>
    public string RunName { get; set; } = "Reqnroll automation – {env} – {date}";
    public BugSettings Bug { get; set; } = new();

    public bool HasConnection =>
        !string.IsNullOrWhiteSpace(OrganizationUrl) && !string.IsNullOrWhiteSpace(Project) && !string.IsNullOrWhiteSpace(Pat);
}

public sealed class BugSettings
{
    public string AreaPath { get; set; } = "";
    public string IterationPath { get; set; } = "";
    public string AssignedTo { get; set; } = "";
    /// <summary>Semicolon separated tags added to every bug.</summary>
    public string Tags { get; set; } = "Automation;Reqnroll";
    /// <summary>1-4. Overridden per scenario by a @priority:P1 tag (P0/P1 → 1, P2 → 2...).</summary>
    public int Priority { get; set; } = 2;
    /// <summary>e.g. "3 - Medium". Leave empty when your process template has no Severity field.</summary>
    public string Severity { get; set; } = "3 - Medium";
    /// <summary>When an open bug with the same title exists, add a comment to it instead of filing a duplicate.</summary>
    public bool SkipIfOpenDuplicate { get; set; } = true;
    /// <summary>Link the bug to the test case from the @TC_ tag ("Tested By" relation).</summary>
    public bool LinkToTestCase { get; set; } = true;
    /// <summary>Extra fields your process requires, e.g. { "Custom.FoundInEnvironment": "QA" }.</summary>
    public Dictionary<string, string> AdditionalFields { get; set; } = new();
}

public sealed class ReportingSettings
{
    public bool Enabled { get; set; } = true;
    /// <summary>{env} is replaced with the environment name in upper case.</summary>
    public string Title { get; set; } = "Test Automation – {env} regression";
    public string ProjectName { get; set; } = "";
    public string Team { get; set; } = "";
    /// <summary>Logo file (relative to the repository root) or https URL.</summary>
    public string Logo { get; set; } = "";
    /// <summary>Where the final HTML report is written (relative to the repository root).</summary>
    public string OutputDir { get; set; } = "TestResults/reporting-labs";
    /// <summary>Raw report.json written by the framework; the HTML is rendered from it.</summary>
    public string DataDir { get; set; } = "TestResults/reporting-labs-data";
    public string HistoryFile { get; set; } = "reporting-labs.history.json";
    public int HistoryKeep { get; set; } = 30;
    /// <summary>Render index.html with "npx reporting-labs merge" (needs Node and "npm install" once).</summary>
    public bool RenderHtml { get; set; } = true;
    /// <summary>Inline screenshots up to EmbedLimitBytes as base64 so the HTML is a single file.</summary>
    public bool EmbedAttachments { get; set; } = true;
    public int EmbedLimitBytes { get; set; } = 2 * 1024 * 1024;
    /// <summary>Open the report in the default browser after a local run: never | always | on-failure.</summary>
    public string Open { get; set; } = "never";
    /// <summary>Breakdown dimensions, filled from tags such as @priority:P1, @owner:qa, @feature:login.</summary>
    /// <remarks>Empty by default: the config binder appends to (not replaces) a pre-filled list. See <see cref="EffectiveDimensions"/>.</remarks>
    public List<string> Dimensions { get; set; } = new();

    public IReadOnlyList<string> EffectiveDimensions =>
        Dimensions.Count > 0
            ? Dimensions.Select(d => d.ToLowerInvariant()).Distinct().ToList()
            : new[] { "priority", "severity", "feature", "owner" };
}

public sealed class ConfigurationException(string message) : Exception(message);
