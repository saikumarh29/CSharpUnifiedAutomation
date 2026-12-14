using Framework.Core.Logging;
using Microsoft.Extensions.Configuration;

namespace Framework.Core.Config;

/// <summary>
/// Loads the configuration once per test run. Sources, lowest to highest precedence:
/// <list type="number">
///   <item>Config/appsettings.env (KEY=VALUE text; Config/appsettings.json is also read if present) – settings shared by every environment</item>
///   <item>Config/environments/{env}.env (or appsettings.{env}.json) – URLs, users, API URLs, test data of one environment</item>
///   <item>Config/secrets*.local.json and Config/environments/{env}.local.env – passwords and PAT (git-ignored)</item>
///   <item>Environment variables prefixed AF_ (AF_Browser__Headless=false, AF_Users__admin__Password=...),
///         also from the git-ignored .env / .env.{env} files at the repository root</item>
///   <item>Explicit overrides (NUnit runsettings TestRunParameters)</item>
/// </list>
/// The environment is picked by TEST_ENV, then AF_Environment, then overrides, then "Environment" in appsettings.
/// </summary>
public static class ConfigManager
{
    public const string EnvVarPrefix = "AF_";
    private static readonly object Gate = new();
    private static FrameworkSettings? _settings;

    public static FrameworkSettings Settings =>
        _settings ?? throw new InvalidOperationException("ConfigManager.Load must be called before Settings is used.");

    public static bool IsLoaded => _settings is not null;

    /// <param name="configDir">Folder that holds appsettings.env (or appsettings.json). Default: {output}/Config.</param>
    /// <param name="overrides">Highest precedence key/values, e.g. from runsettings ("Browser:Headless" = "false").</param>
    public static FrameworkSettings Load(string? configDir = null, IDictionary<string, string?>? overrides = null)
    {
        lock (Gate)
        {
            if (_settings is not null) return _settings;
            _settings = Build(configDir, overrides);
            return _settings;
        }
    }

    /// <summary>Builds settings without caching them (used by the AdoSync tool and for diagnostics).</summary>
    public static FrameworkSettings Build(string? configDir = null, IDictionary<string, string?>? overrides = null)
    {
        configDir ??= Path.Combine(AppContext.BaseDirectory, "Config");
        // .env applies to config inside this repository (tests, AdoSync), not to throw-away folders used by unit tests.
        var useDotEnv = Path.GetFullPath(configDir).StartsWith(PathResolver.RepoRoot, StringComparison.OrdinalIgnoreCase);
        var baseJson = Path.Combine(configDir, "appsettings.json");
        var baseEnv = Path.Combine(configDir, "appsettings.env");
        if (!File.Exists(baseEnv) && !File.Exists(baseJson))
            throw new ConfigurationException($"Neither appsettings.env nor appsettings.json found in '{configDir}'.");

        // 0. .env files at the repository root.
        var fromDotEnv = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (useDotEnv) LoadDotEnv(Path.Combine(PathResolver.RepoRoot, ".env"), fromDotEnv);

        // 1. Work out which environment to load before reading its file.
        var baseConfig = new ConfigurationBuilder()
            .AddJsonFile(baseJson, optional: true)
            .AddInMemoryCollection(ReadEnvFile(baseEnv))
            .Build();
        var env = FirstNonEmpty(
                      System.Environment.GetEnvironmentVariable("TEST_ENV"),
                      System.Environment.GetEnvironmentVariable(EnvVarPrefix + "Environment"),
                      overrides is not null && overrides.TryGetValue("Environment", out var o) ? o : null,
                      baseConfig["Environment"])
                  ?? "demo";

        if (useDotEnv) LoadDotEnv(Path.Combine(PathResolver.RepoRoot, $".env.{env}"), fromDotEnv);

        // The environment's own file: environments/<env>.env (KEY=VALUE) and/or environments/appsettings.<env>.json.
        var envDir = Path.Combine(configDir, "environments");
        var envDotFile = Path.Combine(envDir, $"{env}.env");
        var envJsonFile = Path.Combine(envDir, $"appsettings.{env}.json");
        if (!File.Exists(envDotFile) && !File.Exists(envJsonFile))
            throw new ConfigurationException(
                $"Environment '{env}' has no file: create {envDotFile} (or {envJsonFile}). Known environments: {KnownEnvironments(envDir)}.");
        var envFile = File.Exists(envDotFile) ? envDotFile : envJsonFile;

        // 2. Layer every source (later wins).
        var builder = new ConfigurationBuilder()
            .AddJsonFile(baseJson, optional: true)
            .AddInMemoryCollection(ReadEnvFile(baseEnv))
            .AddJsonFile(envJsonFile, optional: true)
            .AddInMemoryCollection(ReadEnvFile(envDotFile))
            .AddJsonFile(Path.Combine(configDir, "secrets.local.json"), optional: true)
            .AddJsonFile(Path.Combine(configDir, $"secrets.{env}.local.json"), optional: true)
            .AddInMemoryCollection(ReadEnvFile(Path.Combine(envDir, $"{env}.local.env")))
            .AddEnvironmentVariables(EnvVarPrefix);

        var extra = new Dictionary<string, string?>(overrides ?? new Dictionary<string, string?>())
        {
            ["Environment"] = env,
        };
        // Azure Pipelines: fall back to the job token when no PAT was configured.
        var systemToken = System.Environment.GetEnvironmentVariable("SYSTEM_ACCESSTOKEN");
        builder.AddInMemoryCollection(extra);

        var settings = builder.Build().Get<FrameworkSettings>() ?? new FrameworkSettings();
        if (string.IsNullOrEmpty(settings.AzureDevOps.Pat) && !string.IsNullOrEmpty(systemToken))
            settings.AzureDevOps.Pat = systemToken;

        Validate(settings, envFile);
        return settings;
    }

    /// <summary>
    /// Reads KEY=VALUE lines (# comments, optional "export ", optional quotes) into process environment variables,
    /// so they work like real ones: TEST_ENV=qa, Users__admin__Password=..., Browser__Headless=false.
    /// Config keys may be written with or without the AF_ prefix (same style as environments/&lt;env&gt;.env).
    /// A variable that is already set in the shell or CI wins; .env.{env} wins over .env.
    /// </summary>
    public static void LoadDotEnv(string path, ISet<string> fromDotEnv)
    {
        if (!File.Exists(path)) return;
        var count = 0;
        foreach (var (rawKey, value) in ParseDotEnv(path))
        {
            var key = rawKey.Contains("__") && !rawKey.StartsWith(EnvVarPrefix, StringComparison.OrdinalIgnoreCase)
                ? EnvVarPrefix + rawKey
                : rawKey;
            if (System.Environment.GetEnvironmentVariable(key) is not null && !fromDotEnv.Contains(key)) continue;
            System.Environment.SetEnvironmentVariable(key, value);
            fromDotEnv.Add(key);
            count++;
        }
        Log.Info($"Loaded {count} setting(s) from {Path.GetFileName(path)}");
    }

    /// <summary>
    /// Reads a KEY=VALUE config file (appsettings.env, environments/&lt;env&gt;.env) as config keys. Keys are config paths
    /// written with "__" or ":" (App__BaseUrl, Users__admin__Username, Parameters__StoreId); an AF_ prefix is accepted
    /// and dropped. A value in brackets is a list: Reporting__Dimensions=[priority, owner] (empty list: []).
    /// A missing file gives no keys.
    /// </summary>
    public static Dictionary<string, string?> ReadEnvFile(string path)
    {
        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(path)) return values;
        foreach (var (rawKey, value) in ParseDotEnv(path))
        {
            var key = rawKey.StartsWith(EnvVarPrefix, StringComparison.OrdinalIgnoreCase) ? rawKey[EnvVarPrefix.Length..] : rawKey;
            key = key.Replace("__", ":");
            if (value.StartsWith('[') && value.EndsWith(']'))
            {
                var items = value[1..^1].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                for (var i = 0; i < items.Length; i++) values[$"{key}:{i}"] = items[i];
            }
            else
            {
                values[key] = value;
            }
        }
        return values;
    }

    /// <summary>KEY=VALUE lines: # comments, optional "export ", optional quotes, inline " #" comments on unquoted values.</summary>
    public static IEnumerable<(string Key, string Value)> ParseDotEnv(string path)
    {
        foreach (var raw in File.ReadAllLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            if (line.StartsWith("export ", StringComparison.Ordinal)) line = line[7..].TrimStart();
            var eq = line.IndexOf('=');
            if (eq <= 0) continue;
            var key = line[..eq].Trim();
            var value = line[(eq + 1)..].Trim();
            if (value.Length >= 2 && (value[0] == '"' && value[^1] == '"' || value[0] == '\'' && value[^1] == '\''))
                value = value[1..^1];
            else if (value.StartsWith('#'))
                value = "";                        // KEY=   # comment  → empty value
            else if (value.IndexOf(" #", StringComparison.Ordinal) is var hash and >= 0)
                value = value[..hash].TrimEnd();   // inline comment on an unquoted value
            yield return (key, value);
        }
    }

    private static string KnownEnvironments(string envDir)
    {
        if (!Directory.Exists(envDir)) return "none";
        var names = Directory.GetFiles(envDir, "*.env").Select(Path.GetFileNameWithoutExtension)
            .Where(n => n is not null && !n.EndsWith(".local", StringComparison.OrdinalIgnoreCase))
            .Concat(Directory.GetFiles(envDir, "appsettings.*.json")
                .Select(f => Path.GetFileNameWithoutExtension(f)["appsettings.".Length..]))
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n);
        var list = string.Join(", ", names);
        return list.Length == 0 ? "none" : list;
    }

    private static void Validate(FrameworkSettings s, string envFile)
    {
        if (string.IsNullOrWhiteSpace(s.App.BaseUrl))
            throw new ConfigurationException($"App__BaseUrl is empty. Set it in {envFile} or with AF_App__BaseUrl.");

        var ado = s.AzureDevOps;
        if ((ado.Enabled || ado.BugCreationEnabled) && !ado.HasConnection)
        {
            Log.Warn("Azure DevOps integration is switched on but OrganizationUrl, Project or Pat is missing. " +
                     "ADO publishing and bug creation are disabled for this run.");
            ado.Enabled = false;
            ado.BugCreationEnabled = false;
        }

        if (ado.Enabled && ado.TestPlanId <= 0)
        {
            Log.Warn("AzureDevOps:Enabled is true but TestPlanId is not set for this environment; outcomes will not be published.");
            ado.Enabled = false;
        }
    }

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim();
}
