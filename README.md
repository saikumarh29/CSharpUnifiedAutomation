# Test automation framework – C# · Reqnroll · Playwright · Appium · RestAssured.Net

BDD automation framework for web, mobile, desktop and API tests:

- **Reqnroll + NUnit** on .NET 10, one set of hooks, config, report and ADO handling for every kind of test
- **Web**: Playwright .NET · **Mobile** (Android, iOS) and **desktop** (Windows, macOS): Appium · **API**: RestAssured.Net
- **Page Object Model** with one shared actions class per driver: `CommonActions` (web), `AppActions` (mobile/desktop), `ApiActions` (REST)
- **Parallel execution** at scenario level, each scenario in its own isolated browser context
- **Automatic retry** of every failed scenario (3 attempts by default); passed-on-retry is reported as flaky
- **Config controller**: switch environment with one variable; per-environment URLs, users, test plan and parameters
- **Azure DevOps**: publish outcomes to the test plan, file bugs on failure, import test cases as feature files (CLI or MCP)
- **Evidence**: screenshots (on failure, or after every step) and Playwright traces
- **reporting-labs** HTML report (single file, trends, failure clusters, breakdowns)

> **New team or new machine?** Start with the [Setup and Adoption Guide](docs/SETUP-GUIDE.md): prerequisites, configuration, adopting the framework for your app, ADO, CI, troubleshooting and known gaps (including BrowserStack for mobile).
> **Complete visual guide (HTML):** [docs/FRAMEWORK-GUIDE.html](docs/FRAMEWORK-GUIDE.html): how it works, web/API/mobile/desktop, every setting, adding a test, all commands, troubleshooting.

## Quick start

```powershell
# once
npm install                                     # report renderer + Appium server and drivers (Node 20+)

dotnet test tests/Framework.Tests               # default env "demo": public practice shop, no VPN or secrets needed
start TestResults\reporting-labs\index.html     # the report, with a screenshot of every login step
```

What the default run does: web login on the demo shop, REST checks on a public sample API, and Windows Calculator through Appium. The mobile sample is skipped until a device is set up (see [Mobile and desktop apps](#mobile-and-desktop-apps-appium)).

| Kind | Tag | Session | Shared actions | Objects | Sample |
|---|---|---|---|---|---|
| Web | (none) | Playwright browser context | `CommonActions` | `Pages/` | `Features/Demo` |
| Mobile | `@mobile` | Appium, `Appium__MobileProfile` | `AppActions` | `Screens/` | `Features/Mobile` |
| Desktop | `@desktop` | Appium, `Appium__DesktopProfile` | `AppActions` | `Screens/` | `Features/Desktop` |
| API | `@api` | no browser | `ApiActions` (RestAssured.Net) | `Api/` | `Features/Api` |

Run one kind: `dotnet test tests/Framework.Tests --filter "Category=api"` (or `mobile`, `desktop`).

### Demo environment

`demo` (the default and only environment) points at https://www.saucedemo.com, a public practice shop, and https://jsonplaceholder.typicode.com for the API tests. Its users and password are printed on the site's own login page, so `Config/environments/demo.env` holds them directly. Its web suite is `Features/Demo/DemoLogin.feature`: valid login, logout, locked-out user and wrong password.

## Project layout

```
src/Framework.Core/                Reusable engine (no app-specific code)
  Config/                          FrameworkSettings, ConfigManager (layered config), PathResolver
  Browser/                         BrowserPool (browser per parallel worker), BrowserSession (context, page, screenshots, trace)
  Appium/                          AppiumServer (auto-start), AppiumSession (driver from a config profile, screenshots, page source)
  Api/                             ApiSession (records every call for the report), ApiActions ★ REST actions + assertions
  Utils/CommonActions.cs           ★ every reusable web action + assertion, used by all pages
  Utils/AppActions.cs              ★ every reusable mobile/desktop action + assertion, used by all screens
  Utils/TestDataGenerator.cs       unique, parallel-safe test data
  AzureDevOps/                     AdoClient, AdoTestResultPublisher, AdoBugService, AdoTestCaseReader
  Reporting/                       reporting-labs report.json writer + HTML render
  Model/                           ScenarioOutcome, IScenarioSession, tag parsing (@TC_, @priority:)
tests/Framework.Tests/             The suites: Demo web, Mobile, Desktop, API
  Features/<Area>/*.feature        Gherkin
  Pages/Base/BasePage.cs           parent of every page: exposes Actions + Settings
  Pages/<Area>/<Name>Page.cs       locators + page flows only
  Screens/Base/BaseScreen.cs       parent of every native screen (mobile/desktop): exposes AppActions + Settings
  Screens/<Area>/<Name>Screen.cs   locators (accessibility ids) + screen flows only
  Api/Base/BaseApi.cs              parent of every API object: exposes ApiActions
  Api/<Area>/<Name>Api.cs          endpoints + payloads only;  Api/Schemas/*.schema.json for contract checks
  StepDefinitions/<Area>/          steps call page methods only
  Hooks/                           TestRunHooks (once per run), ScenarioHooks (per scenario)
  Config/                          appsettings.env (framework settings), environments/<env>.env (+ .local.env secrets)
apps/                              mobile app binaries (git-ignored) + how to get the sample app
scripts/start-android-emulator.ps1 sets ANDROID_HOME/JAVA_HOME, starts the emulator, waits for boot (-RunTests runs @mobile)
package.json                       Node tooling: reporting-labs, Appium 3 + drivers (versions pinned to work together)
tests/Framework.Core.Tests/        Unit tests for config, tags and the ADO integration (fake HTTP, no PAT needed)
tools/AdoSync/                     CLI: ADO test cases → .feature files
.claude/agents/ado-to-reqnroll.md  Claude agent: ADO test case → feature + steps + pages (uses the MCP servers)
.mcp.json                          Azure DevOps + Playwright MCP servers
```

## Page Object Model rules

The same three rules apply to web pages, native screens and API objects:

1. A page/screen/API class holds **private locators (or endpoints) and its own flows**. It inherits `BasePage`, `BaseScreen` or `BaseApi` and does every action through `Actions`.
2. **Generic actions live only in the shared actions class**: `CommonActions` (web), `AppActions` (mobile + desktop), `ApiActions` (REST). Need "drag and drop" or "assert row count"? Add it there once; everything of that kind gets it.
3. Step definitions get pages/screens/API objects by constructor injection and call their methods. No locators, waits or HTTP in steps.

```csharp
public sealed class DemoLoginPage(CommonActions actions, FrameworkSettings settings) : BasePage(actions, settings)
{
    private ILocator UsernameInput => Actions.ByAttribute("data-test", "username");
    private ILocator PasswordInput => Actions.ByAttribute("data-test", "password");
    private ILocator LoginButton   => Actions.ByAttribute("data-test", "login-button");

    public async Task LoginAsync(string user, string password)
    {
        await Actions.FillAsync(UsernameInput, user, "Username");
        await Actions.FillAsync(PasswordInput, password, "Password", secret: true);   // masked in logs
        await Actions.ClickAsync(LoginButton, "Login button");
    }
}
```

`CommonActions` groups: **Locators** (`Locate`, `ByRole`, `ByLabel`, `ByText`, `ByPlaceholder`, `ByTestId`, `ByAttribute`, `ById`) ·
**Navigation** (`NavigateAsync`, `ReloadAsync`, `GoBackAsync`) ·
**Interaction** (`ClickAsync`, `DoubleClickAsync`, `HoverAsync`, `FillAsync`, `TypeAsync`, `ClearAsync`, `PressAsync`, `SelectByLabelAsync`, `SelectByValueAsync`, `SetCheckedAsync`, `UploadFileAsync`, `ClickAndSwitchToNewPageAsync`, `HandleDialogAsync`) ·
**Read** (`GetTextAsync`, `GetValueAsync`, `GetAttributeAsync`, `CountAsync`, `GetAllTextsAsync`, `IsVisibleAsync`) ·
**Waits** (`WaitForVisibleAsync`, `WaitForHiddenAsync`, `WaitForUrlAsync`, `WaitForNetworkIdleAsync`, `WaitForResponseAsync`) ·
**Assertions** (`ShouldBeVisibleAsync`, `ShouldBeHiddenAsync`, `ShouldHaveTextAsync`, `ShouldContainTextAsync`, `ShouldHaveValueAsync`, `ShouldBeEnabledAsync`, `ShouldBeDisabledAsync`, `ShouldBeCheckedAsync`, `ShouldHaveCountAsync`, `ShouldHaveAttributeAsync`, `ShouldHaveUrlContainingAsync`, `ShouldHaveTitleAsync`, `ShouldBeEqual`).
Assertions retry until `Timeouts__ExpectMs` passes, so there are no fixed sleeps.

## Mobile and desktop apps (Appium)

Appium 3 and its drivers are project dependencies (`npm install`); the server is **started automatically** for the run when a `@mobile`/`@desktop` scenario needs it and nothing answers on `Appium__ServerUrl`, and stopped afterwards (log: `TestResults/appium.log`). Point `Appium__ServerUrl` at a grid or device cloud to use that instead.

Targets are **profiles** of capabilities in config, so switching device, platform or app needs no code change:

```bash
# Config/appsettings.env
# @mobile runs by itself when an emulator/phone is connected (else skipped); @desktop runs on Windows
Appium__MobileProfile=android      # or ios
Appium__DesktopProfile=windows
Appium__Profiles__android__platformName=Android
Appium__Profiles__android__automationName=UiAutomator2
Appium__Profiles__android__app=apps/Android.SauceLabs.Mobile.Sample.app.2.7.1.apk
Appium__Profiles__windows__platformName=Windows
Appium__Profiles__windows__automationName=NovaWindows
Appium__Profiles__windows__app=Microsoft.WindowsCalculator_8wekyb3d8bbwe!App
```

Capability names are written **without** `appium:`; it is added for you, `true`/numbers become typed values, and a relative `app` path is resolved from the repo root. Override any of them per environment file, in `.env` or per run: `Appium__Profiles__android__deviceName=Pixel_8`.

- **Desktop** (`@desktop`): Windows apps through the NovaWindows driver (UI Automation, no WinAppDriver or developer mode needed). The sample drives Windows Calculator. Locate controls by AutomationId with `Actions.ByAccessibilityId(...)`; find ids with Accessibility Insights or the `page-source.xml` attached to a failed scenario. Desktop features are `@nonparallel` (one desktop) and need a logged-in desktop session (true on Microsoft-hosted Windows agents).
- **Mobile** (`@mobile`): the sample is a public shop app with the same accounts as the demo web site; setup in [apps/README.md](apps/README.md). Accessibility ids work on Android and iOS alike, so one screen class serves both.
- **Evidence**: screenshots as set by `Evidence__Screenshot` (every step by default), plus the app's element tree (`page-source.xml`) when a scenario fails. Retry, report and ADO work as for web.
- Version note: Appium 3.9.1 with NovaWindows 1.5.0, UiAutomator2 8.7.3 and XCUITest 12.22.8 (`npm run appium:ios`). Newer UiAutomator2/XCUITest releases need Appium 4, which the Windows driver does not support yet, so keep these pinned together.

## API tests (RestAssured.Net)

`@api` scenarios start no browser. `ApiActions` wraps RestAssured.Net (`Given().When().Get().Then()`), takes base URL, default headers and timeout from a **named API** in config, and records every request/response, attached to the report as **API calls**:

```bash
Apis__jsonplaceholder__BaseUrl=https://jsonplaceholder.typicode.com    # environments/<env>.env
Apis__jsonplaceholder__TimeoutMs=60000                                 # appsettings.env, only to change the 30 s default
Apis__myapi__Headers__Authorization=Bearer ...                         # environments/<env>.local.env (masked in logs)
```

```csharp
public sealed class PostsApi(ApiActions actions) : BaseApi(actions)
{
    protected override string ApiName => "jsonplaceholder";
    public void GetPost(int id) => Actions.Get(ApiName, $"/posts/{id}");
    public void CreatePost(string title, string body, int userId) =>
        Actions.Post(ApiName, "/posts", new Post { Title = title, Body = body, UserId = userId });
}
```

Reusable response steps (`StepDefinitions/Api/ApiResponseSteps.cs`): status code, field equals / not empty (JSON path: `title`, `$.items[0].id`), item count, a field in every item, JSON schema (`Api/Schemas/<name>.schema.json`), response time, header. In code: `Actions.Json<T>(path)`, `Actions.As<T>()`, `Actions.Save("id", "$.id")` for later steps, and `Actions.Last` for any other RestAssured check.

## Configuration and environments

All configuration is plain text: **`KEY=VALUE`** lines with a comment above each setting. `__` separates levels
(`Browser__Headless=true`), a list is written `[a, b]`. Full description: [docs/SETUP-GUIDE.md](docs/SETUP-GUIDE.md#5-configuration-how-everything-is-controlled).

| # | File (lowest → highest precedence) | Holds | Committed |
|---|--------|-------|---|
| 1 | `Config/appsettings.env` | framework settings for all environments: workers, retries, browser, timeouts, screenshots, Appium, ADO, report | yes |
| 2 | `Config/environments/<env>.env` | environment details: site URL, users, API URLs, values that differ per environment | yes (no real passwords) |
| 3 | `Config/environments/<env>.local.env` | passwords, PAT, tokens of that environment | no (git-ignored) |
| 4 | `.env`, `.env.<env>` at the repo root | your machine's own overrides | no (git-ignored) |
| 5 | variables `AF_<key>` (shell, pipeline) | CI and one-off overrides | – |
| 6 | runsettings `TestRunParameters` | per-run overrides | – |

Any key of `appsettings.env` can be overridden in a later file with the same name (e.g. `Browser__Headless=false` in `qa.env`).

An environment file (`Config/environments/demo.env`):

```bash
App__BaseUrl=https://www.saucedemo.com
Users__standard__Username=standard_user
Users__standard__Password=secret_sauce          # public demo password; real ones go in demo.local.env
Apis__jsonplaceholder__BaseUrl=https://jsonplaceholder.typicode.com
# Parameters__StoreId=1001                      # only values that differ per environment
AzureDevOps__TestPlanId=0
```

**Environments**: `demo` (default).
**Add an environment**: copy `Config/environments/demo.env` to `<name>.env` and change the values. Put real passwords in `<name>.local.env` (git-ignored; copy `example.local.env.template`).
**Switch environment**: `$env:TEST_ENV='<name>'; dotnet test tests/Framework.Tests` (or `dotnet test -e TEST_ENV=<name>`, or `TEST_ENV=<name>` in `.env`).
**Test data** (inputs, expected messages) is written in the **feature files**, e.g. `Then I should see the login error "Sorry, this user has been locked out."`. The environment file holds only environment details.
**Per-environment values**: only for values that really differ between environments (store id, account number): `Parameters__<key>=value` in the environment file, read with `Settings.Parameter("<key>")`. A missing value fails with a message naming the file and key.
**Users**: `Users__<name>__Username` / `__Password`. Use `Settings.User("standard")` or the step `When I log in to the demo shop as the "standard" user`.

**Locators**: each page object chooses how to find each element: `ByRole`/`ByLabel`/`ByText` (preferred), `ById("email")`, `ByTestId("save")` (`data-testid`), or any attribute with `ByAttribute("data-qa", "save")`. Nothing about locators is set in config.
**Screenshots**: `Evidence__Screenshot=Always` (after every step, the whole flow; the default), `OnFailure` or `Never`. A `@screenshots` tag forces `Always` for one feature or scenario.

**Machine overrides**: copy `.env.example` to `.env` at the repo root (git-ignored). Same keys; `.env.<env>` is read after it for one environment. Variables already set in the shell or CI win:

```powershell
$env:AF_Browser__Headless='false'          # watch the browser
$env:AF_Browser__Channel='msedge'          # Edge (or chrome); AF_Browser__Name=firefox|webkit
$env:AF_Evidence__Screenshot='OnFailure'   # Never | OnFailure | Always
$env:AF_Evidence__Trace='Always'           # Playwright trace (open at https://trace.playwright.dev)
```

## Parallel execution

Scenarios run in parallel. Each scenario gets its own browser context; launched browsers are pooled and reused, one per worker.
The number of workers is config: `Execution__Workers` in `Config/appsettings.env` (default 4, `1` = one at a time).
NUnit needs it before any test starts, so it is applied when the test project is built (`dotnet test` builds first):

```powershell
$env:AF_Execution__Workers='6'; dotnet test tests/Framework.Tests   # or Execution__Workers=6 in .env
```

Tag a feature or scenario `@nonparallel` to run it alone. Use unique data from `TestDataGenerator` so parallel scenarios never collide.

## Retry

Every scenario is retried automatically when it fails: assertion failures, Playwright timeouts and any other exception. No tags are needed. The count is config, read when the run starts:

```bash
Execution__RetryAttempts=3     # total attempts: 3 = first run + 2 retries, 1 = no retry
```

Set it in `appsettings.env`, per environment file, in `.env`, or with `AF_Execution__RetryAttempts`. A tag overrides it for one feature or scenario: `@Retry(5)`, or `@Retry(1)` for no retry. (`reqnroll.json` → `NRetrySettings` only switches retry on for every scenario; its `maxRetries` number is not used.)

Each attempt gets a fresh browser context and its own failure screenshot and trace. After the run, attempts are grouped per scenario:

| Final result | Report | ADO result | ADO bug |
|---|---|---|---|
| Passed first time | passed | Passed | – |
| Failed, then passed on retry | **flaky**, every attempt shown as a retry tab | Passed, comment "Flaky: passed on attempt n" | none |
| Failed on every attempt | failed, every attempt shown | Failed | one bug (from the last attempt) |

ADO results and bugs are sent once, at the end of the run, so a flaky scenario never files a bug.

## Running a subset

Reqnroll turns tags into NUnit categories:

```powershell
dotnet test tests/Framework.Tests --filter "Category=smoke"
dotnet test tests/Framework.Tests --filter "Category=login&Category=regression"
dotnet test tests/Framework.Tests --filter "Name~LogOn"
```

## Azure DevOps

All ADO work is off by default. Turn it on per run or per environment:

```bash
# appsettings.env (or .env / AF_ variables for one run)
AzureDevOps__Enabled=true               # publish scenario outcomes to the test plan
AzureDevOps__BugCreationEnabled=true    # file a bug when a scenario fails
AzureDevOps__OrganizationUrl=https://your-org.visualstudio.com
AzureDevOps__Project=your-project
AzureDevOps__ResultMode=TestRun         # or TestPoint
# environments/<env>.env
AzureDevOps__TestPlanId=123456
```

PAT scopes: **Work Items (Read & write)** and **Test Management (Read & write)**. Put the PAT in `environments/<env>.local.env` or `.env` (`AzureDevOps__Pat=...`), or `AF_AzureDevOps__Pat`. In Azure Pipelines `SYSTEM_ACCESSTOKEN` is used when no PAT is set.

- **Linking**: tag a scenario `@TC_<testCaseId>`. The test point is found automatically in whichever suite of the plan holds the test case, so no suite id is needed.
- **TestRun mode** (default) creates one ADO test run per execution and adds one result per scenario, with error, duration and screenshots/trace attached. **TestPoint mode** only sets the outcome of the test point (lighter, no run history).
- **Bugs**: title `[Automation][ENV] Feature: Scenario failed`, repro steps with every step and the error, priority from `@priority:Px`, screenshot attached, "Tested By" link to the test case. When an open bug with the same title already exists, it gets a comment instead of a duplicate. Area path, iteration, assignee, severity and any custom required fields (`AzureDevOps__Bug__AdditionalFields__<Field>`) are configurable.
- ADO errors are logged and never change a test result.

### Fetching test cases from ADO

```powershell
dotnet run --project tools/AdoSync -- --test-case 123456 123457 --feature "Demo shop login"
dotnet run --project tools/AdoSync -- --suite 123456:123458          # planId:suiteId
```

This writes a draft feature to `tests/Framework.Tests/Features/Imported/` with `@TC_` and priority tags. Review the step wording before you commit it.

**With MCP (Claude Code)**: `.mcp.json` registers the Azure DevOps MCP server (it signs you in with your Microsoft account on first use) and the Playwright MCP server. Ask Claude to *"automate ADO test case 123456"*: the `ado-to-reqnroll` agent fetches the case, reuses existing steps and generates the feature, steps and page objects following the POM rules above.

## Reports and evidence

After every run:

| Output | Where |
|--------|-------|
| reporting-labs HTML report | `TestResults/reporting-labs/index.html` |
| raw report data | `TestResults/reporting-labs-data/report.json` |
| screenshots, traces | `TestResults/artifacts/<scenario>/` |
| TRX (Azure Pipelines Tests tab, with attachments) | `TestResults/trx/` |
| run history (trend, new vs known failures) | `reporting-labs.history.json` (cache it in CI to keep trends) |

The report uses the reporting-labs dimensions: tag scenarios `@priority:P1`, `@owner:<team>`, `@feature:<area>` to fill the breakdown charts. ADO test case and bug ids become links. Re-render without re-running: `npm run report`.

## Adding a test

1. Feature: `Features/<Area>/<Name>.feature` with `@TC_<id> @priority:Px`.
2. Page: `Pages/<Area>/<Name>Page.cs : BasePage` with locators and flows through `Actions`.
3. Steps: `StepDefinitions/<Area>/<Name>Steps.cs` calling the page.
4. Test data (inputs, expected texts) in the feature file. Environment details (URL, `Users__…`, values that differ per environment) in `environments/<env>.env`; secrets in `<env>.local.env`.

## CI

`azure-pipelines.yml` has parameters for environment, filter, workers, ADO publishing and bug creation. It publishes the TRX results and the report as an artifact. Set the secret variable `ADO_PAT` if you publish to ADO (the job token is used otherwise).
