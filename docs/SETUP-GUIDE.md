# Test Automation Framework – Setup and Adoption Guide

This guide is for a team that wants to start using this framework, either on a new machine or for a new application.
It covers everything end to end:
- what is in the framework;
- what to install;
- what to change for your own app;
- how every part is controlled;
- how Azure DevOps (ADO) and the pipeline connect;
- what is still missing.

If you only want to try it, do section 3 ("First run in 10 minutes"). If you are taking it over for your own app,
follow section 6 ("Adopting the framework for a new team").

---

## Contents

1. [What the framework gives you](#1-what-the-framework-gives-you)
2. [Machine prerequisites](#2-machine-prerequisites)
3. [First run in 10 minutes](#3-first-run-in-10-minutes)
4. [How the repository is organised](#4-how-the-repository-is-organised)
5. [Configuration: how everything is controlled](#5-configuration-how-everything-is-controlled)
6. [Adopting the framework for a new team (checklist)](#6-adopting-the-framework-for-a-new-team-checklist)
7. [Writing tests (web, mobile, desktop, API)](#7-writing-tests)
8. [Tags reference](#8-tags-reference)
9. [Running tests: filters, parallel, retry](#9-running-tests)
10. [Evidence and reports](#10-evidence-and-reports)
11. [Azure DevOps integration (PAT, test plans, bugs, MCP)](#11-azure-devops-integration)
12. [Mobile and desktop (Appium)](#12-mobile-and-desktop-appium)
13. [CI pipeline (Azure Pipelines)](#13-ci-pipeline-azure-pipelines)
14. [Troubleshooting](#14-troubleshooting)
15. [Known gaps and what is needed to close them](#15-known-gaps)
16. [Mobile on real devices with BrowserStack: gap analysis](#16-mobile-on-real-devices-with-browserstack-gap-analysis)
17. [One-page checklist](#17-one-page-checklist)

---

## 1. What the framework gives you

| Area | What you get |
|---|---|
| **Language / BDD** | C# (.NET 10), Reqnroll (Gherkin `.feature` files), NUnit runner |
| **Web** | Playwright .NET. Chromium by default; Edge, Chrome, Firefox and WebKit by config |
| **Mobile** | Appium 3 for Android (UiAutomator2) and iOS (XCUITest) |
| **Desktop** | Appium 3 for Windows apps (NovaWindows driver); macOS through the Mac2 driver |
| **API** | RestAssured.Net: `Given().When().Get().Then()` style, JSON path checks, JSON schema validation |
| **Design** | Page Object Model. One shared actions class per driver type (`CommonActions`, `AppActions`, `ApiActions`) |
| **Config** | Plain-text `KEY=VALUE` files: shared settings → one file per environment → git-ignored secrets → `.env` / variables |
| **Parallel** | 4 workers by default. One browser per worker, a fresh context per scenario |
| **Retry** | Every failing scenario is retried, 3 attempts in total. Flaky results are recognised |
| **Evidence** | Screenshots (on failure, or after every step), Playwright trace, Appium page source, API call logs |
| **Report** | reporting-labs HTML report with trends, flaky detection, breakdowns, screenshots inline |
| **ADO** | Publish results to a test plan, create bugs on failure, import test cases as feature files (CLI or MCP) |
| **CI** | `azure-pipelines.yml` with environment, filter, worker and ADO switches |

What runs today, against the `demo` environment:

| Suite | Target | Tests |
|---|---|---|
| Web login | https://www.saucedemo.com (public practice shop) | 4 |
| API | https://jsonplaceholder.typicode.com (public fake REST API) | 6 |
| Desktop | Windows Calculator | 5 |
| Mobile | Sauce Labs sample shop app (Android emulator) | 3 (needs an emulator or phone) |
| Framework unit tests | config, tags, ADO client (fake HTTP) | 18 |

The sample apps exist only to prove that every part works. A new team replaces them with its own app (section 6).

---

## 2. Machine prerequisites

### Required for everybody (web + API)

| Tool | Version | Check | Notes |
|---|---|---|---|
| .NET SDK | 10.x | `dotnet --version` | https://dotnet.microsoft.com/download |
| Node.js | 20.19+, 22.12+ or 24+ | `node -v` | Needed for the reporting-labs report and Appium |
| Git | any | `git --version` | |
| PowerShell | 5.1+ (built into Windows) | | Scripts and examples use PowerShell |
| IDE | Visual Studio 2022 17.14+, Rider, or VS Code + C# Dev Kit | | Install the **Reqnroll** extension for Gherkin support |

Playwright browsers are downloaded automatically on the first run (`Browser__AutoInstall=true`).
On a machine without internet access to the Playwright CDN, run
`pwsh tests/Framework.Tests/bin/Debug/net10.0/playwright.ps1 install` once with a proxy, or use `Browser__Channel=msedge`
to use the installed Edge.

### Extra for desktop tests (Windows apps)

Nothing extra. The Windows driver comes with `npm install` and needs a logged-in desktop session. It does not need developer mode or WinAppDriver.

### Extra for Android tests

| Tool | How |
|---|---|
| Android SDK command-line tools | Android Studio, or "Command line tools only" from https://developer.android.com/studio |
| SDK packages | `platform-tools`, `emulator`, `build-tools;34.0.0`, `platforms;android-34`, `system-images;android-34;google_apis;x86_64` |
| JDK 17+ | Android Studio ships one; or any JDK 17/21 |
| An emulator (AVD) **or** a real phone | AVD used here: `Pixel_6_API_34` |
| Hardware acceleration | Windows Hypervisor Platform (WHPX) enabled, or Android Emulator hypervisor driver |
| Free memory | about **2.5 GB free** to boot the emulator (2 GB of phone RAM + the emulator) |

### Extra for iOS tests

A Mac with Xcode and the iOS simulator, then `npm run appium:ios`. iOS can't run on Windows.

---

## 3. First run in 10 minutes

```powershell
git clone <repo-url> automation
cd automation

npm install                                   # reporting-labs + Appium 3 + Windows/Android drivers
dotnet build                                  # restores NuGet packages, generates Reqnroll code
dotnet test tests/Framework.Tests             # web + API + desktop (mobile is skipped until enabled)

start TestResults\reporting-labs\index.html   # open the report
```

Expected: web 4 passed, API 6 passed, desktop 5 passed, mobile 3 skipped.

Run only one kind:

```powershell
dotnet test tests/Framework.Tests --filter "Category=api"
dotnet test tests/Framework.Tests --filter "Category=ui"
dotnet test tests/Framework.Tests --filter "Category=desktop"
.\scripts\start-android-emulator.ps1 -RunTests          # mobile: sets env, starts emulator, runs @mobile
```

---

## 4. How the repository is organised

```
AutomationFramework.sln
Directory.Build.props                  .NET version and compiler settings for every project
package.json                           Node tooling: reporting-labs, Appium 3 + drivers (versions pinned together)
azure-pipelines.yml                    CI pipeline
.mcp.json                              MCP servers for Claude Code (Azure DevOps, Playwright)
.claude/agents/ado-to-reqnroll.md      Claude agent: ADO test case → feature + steps + pages
scripts/start-android-emulator.ps1     Android env vars + emulator start + optional mobile run
apps/                                  Mobile app binaries (git-ignored) + README on getting them
docs/SETUP-GUIDE.md                    This guide

src/Framework.Core/                    THE ENGINE – no app-specific code; teams normally don't change it
  Config/        FrameworkSettings (every setting), ConfigManager (layering), PathResolver
  Browser/       BrowserPool (one browser per worker), BrowserSession (context, page, screenshots, trace)
  Appium/        AppiumServer (auto-start/stop), AppiumSession (driver from a config profile)
  Api/           ApiSession (records calls), ApiActions ★
  Utils/         CommonActions ★ (web), AppActions ★ (mobile/desktop), TestDataGenerator
  AzureDevOps/   AdoClient, AdoTestResultPublisher, AdoBugService, AdoTestCaseReader, AdoRunFinalizer
  Reporting/     reporting-labs writer
  Model/         ScenarioOutcome, OutcomeStore (retry grouping), IScenarioSession, tag parsing

tests/Framework.Tests/                 YOUR TESTS – this is what a team changes
  Config/appsettings.env               framework settings, KEY=VALUE with a comment per setting
  Config/environments/<env>.env        one file per environment: URL, users, API URLs
  Config/environments/<env>.local.env  passwords/tokens of that environment (git-ignored; see example.local.env.template)
  Features/<Area>/*.feature            Gherkin scenarios
  Pages/Base/BasePage.cs + Pages/<Area>/*Page.cs            web page objects
  Screens/Base/BaseScreen.cs + Screens/<Area>/*Screen.cs    mobile/desktop screen objects
  Api/Base/BaseApi.cs + Api/<Area>/*Api.cs + Api/Schemas/   API objects + JSON schemas
  StepDefinitions/<Area>/*Steps.cs     step definitions (call page/screen/API objects only)
  Hooks/                               TestRunHooks (once per run), ScenarioHooks (per scenario)
  reqnroll.json                        retry settings, @nonparallel tag
  test.runsettings                     result folder, per-run overrides
  AssemblyInfo.cs                      parallel scope

tests/Framework.Core.Tests/            unit tests of the engine (no browser, no PAT)
tools/AdoSync/                         CLI: ADO test cases → .feature files
```

★ = the ONE place for reusable actions and assertions of that driver type. Pages, screens, API objects and steps never call
Playwright, Appium or RestAssured directly.

---

## 5. Configuration: how everything is controlled

All configuration is plain text in **`KEY=VALUE`** files (the `.env` format), with a comment above each setting that says
what it does. No JSON to edit.

### 5.1 The files and their order (lowest → highest precedence)

| # | File / source | What goes there | Committed? |
|---|---|---|---|
| 1 | `Config/appsettings.env` | **Framework settings**, the same for every environment: workers, retries, browser, timeouts, screenshots, Appium, ADO, report | Yes |
| 2 | `Config/environments/<env>.env` (e.g. `qa.env`) | **Environment details**: site URL, users, API URLs, values that differ per environment, ADO test plan. **Not test data**: that is in the feature files | Yes (no real passwords) |
| 3 | `Config/environments/<env>.local.env` | Passwords, PAT, tokens of that environment | **No** (git-ignored) |
| 4 | `.env` and `.env.<env>` at the repo root | Your machine's own overrides (any key), secrets | **No** (git-ignored) |
| 5 | Shell / pipeline variables `AF_<key>` | CI values and one-off overrides | – |
| 6 | `test.runsettings` → `TestRunParameters` | Per-run overrides | – |

A later file overrides only the keys it sets. **Every key of `appsettings.env` can be overridden in any later file with the
same name**: for example, `Browser__Headless=false` in `qa.env` makes only qa run with a visible browser.

(JSON is still read if a team prefers it: `Config/appsettings.json`, `environments/appsettings.<env>.json`,
`Config/secrets*.local.json`. Don't mix both styles for the same keys.)

### 5.2 The format

```bash
# A comment explains the setting below it
Section__Key=value                 # "__" separates levels:  Browser__Headless  =  Browser → Headless
Users__admin__Username=admin@corp  # deeper levels work the same way
Reporting__Dimensions=[priority, owner]   # a list goes in brackets; [] = empty list
Browser__Locale=en-GB, fallback    # no quotes needed, spaces and commas are fine
Users__admin__Password="p@ss # 1"  # quotes only to keep " #" or leading/trailing spaces
```

- `#` starts a comment (also at the end of a line, after a space).
- `true`/`false` and numbers are just written as text; they are converted for you.
- Keys are not case-sensitive. An `AF_` prefix is allowed and ignored, so the same line works in a file and as a variable.

### 5.3 Picking the environment

Order of precedence:
1. `TEST_ENV` (shell, pipeline or root `.env`)
2. `AF_Environment`
3. `Environment=` in `appsettings.env`
4. the default, `demo`

```powershell
$env:TEST_ENV='qa'; dotnet test tests/Framework.Tests
dotnet test tests/Framework.Tests -e TEST_ENV=qa           # same, without changing the shell
```

An unknown environment fails at once with the list of known ones.

### 5.4 The environment file (one per environment)

`tests/Framework.Tests/Config/environments/qa.env`:

```bash
# Web application
App__BaseUrl=https://qa.my-app.example

# Users (passwords of real systems go in qa.local.env)
Users__admin__Username=admin@company
Users__standard__Username=user1@company

# APIs
Apis__orders__BaseUrl=https://qa-api.my-app.example/orders

# Values that DIFFER per environment (Settings.Parameter("StoreId")). Test data is NOT here: it is in the feature files.
Parameters__StoreId=1001

# ADO test plan of this environment
AzureDevOps__TestPlanId=123456

# Optional: any framework setting just for this environment
# Browser__Headless=false
# Execution__RetryAttempts=1
```

- `App__BaseUrl` is the web app. Pages navigate relative to it.
- `Users__<name>__Username` / `__Password`: read in code with `Settings.User("admin")`.
- `Apis__<name>__BaseUrl`: one per REST API. The timeout and default headers are in `appsettings.env`.
- `Parameters__<key>`: only a value that really differs per environment (store id, account number). Read it with `Settings.Parameter("StoreId")`.
  Test data (inputs, expected messages) is written in the feature files, not here.
  A missing key fails with a message naming the file and the key.

**Add an environment:** copy `environments/demo.env` to `environments/<name>.env` and change the values. No code change.

### 5.5 Secrets (never committed)

Copy `environments/example.local.env.template` to `environments/<env>.local.env`:

```bash
Users__admin__Password=<password>
Users__standard__Password=<password>
AzureDevOps__Pat=<PAT>
Apis__orders__Headers__Authorization=Bearer <token>
```

- `.gitignore` excludes `**/Config/environments/*.local.env`, `.env` and `.env.*` (except `.env.example`).
- Secrets for all environments at once, or just for your machine, can also go in the root `.env`.
- In CI, use pipeline secret variables mapped to `AF_` variables (section 13).
- Secret headers (`Authorization`, `Cookie`, `X-Api-Key`…) and fields marked `secret: true` are masked in logs and reports.

### 5.6 Machine overrides: root `.env` and variables

.NET does not read `.env` files by itself; the framework does. Copy `.env.example` to `.env` at the repository root:

```bash
TEST_ENV=qa
Execution__Workers=6
Execution__RetryAttempts=2
Browser__Headless=false
Evidence__Screenshot=OnFailure
Users__admin__Password=...        # secrets are fine here too: .env is git-ignored
```

- `.env.<env>` (e.g. `.env.qa`) is read after `.env`, for that environment only.
- A variable already set in the shell or the pipeline always wins over the files.
- The same keys work as variables with the `AF_` prefix:
  ```powershell
  $env:AF_Browser__Headless='false'; $env:AF_App__BaseUrl='https://feature-x.my-app.example'
  ```
- Used by the tests, by AdoSync and by the build (for `Execution__Workers`).

### 5.7 All settings and their defaults

`appsettings.env` lists only the settings teams normally change. Every other setting already has a sensible default in
the code. **To change one, add its line to `appsettings.env`** (or to an environment file, `.env`, or an `AF_` variable).

**In `appsettings.env` (changed regularly):**

| Key | Value in the file | Meaning |
|---|---|---|
| `Environment` | `demo` | Environment when `TEST_ENV` is not set |
| `Execution__Workers` | `4` | Scenarios at the same time (applied at build) |
| `Execution__RetryAttempts` | `3` | Total attempts of a failing scenario |
| `Browser__Name` / `Browser__Channel` / `Browser__Headless` | `chromium` / *(bundled)* / `true` | Which browser, visible or not |
| `Evidence__Screenshot` / `Evidence__Trace` | `Always` / `OnFailure` | Screenshots and Playwright trace |
| `Reporting__Title` / `Reporting__ProjectName` | `Test Automation – {env} regression` / `Test Automation` | Report header |
| `AzureDevOps__Enabled` / `AzureDevOps__BugCreationEnabled` | `false` / `false` | Publish results / create bugs |
| `AzureDevOps__OrganizationUrl` / `AzureDevOps__Project` | your org / project | ADO connection |
| `Appium__MobileProfile` / `Appium__DesktopProfile` | `android` / `windows` | Which device profile is used |
| `Appium__ServerUrl` | `http://127.0.0.1:4723` | Appium server (local, grid or cloud) |
| `Appium__Profiles__<profile>__<capability>` | Android, iOS, Windows profiles | Device and **app path** per profile |

**Defaults in code (add a line only to change them):**

| Key | Default | Meaning |
|---|---|---|
| `Browser__SlowMoMs` | `0` | Slow every action down (ms), to watch a test |
| `Browser__ViewportWidth` / `Browser__ViewportHeight` | `1500` / `900` | Window size |
| `Browser__IgnoreHttpsErrors` | `true` | Accept self-signed certificates |
| `Browser__Locale` | `en-GB` | Browser language/format |
| `Browser__AutoInstall` | `true` | Download Playwright browsers on first run |
| `Browser__Args` | `[]` | Extra browser arguments, e.g. `[--start-maximized]` |
| `Timeouts__DefaultMs` | `30000` | Max wait for one action |
| `Timeouts__NavigationMs` | `60000` | Max wait for a page load |
| `Timeouts__ExpectMs` | `15000` | How long an assertion keeps retrying |
| `Evidence__FullPage` | `true` | Whole-page screenshots |
| `Evidence__OutputDir` | `TestResults/artifacts` | Screenshots, traces, API logs |
| `AzureDevOps__TestPlanId` | `0` | Test plan (set it per environment file) |
| `AzureDevOps__ResultMode` | `TestRun` | `TestRun` or `TestPoint` |
| `AzureDevOps__RunName` | `Reqnroll automation – {env} – {date}` | Name of the ADO test run |
| `AzureDevOps__Bug__AreaPath` / `IterationPath` / `AssignedTo` | *(ADO default)* | Where bugs go |
| `AzureDevOps__Bug__Tags` | `Automation;Reqnroll` | Bug tags |
| `AzureDevOps__Bug__Priority` / `Severity` | `2` / `3 - Medium` | Bug priority (a `@priority:Px` tag overrides) and severity |
| `AzureDevOps__Bug__SkipIfOpenDuplicate` | `true` | Comment on an open bug instead of a duplicate |
| `AzureDevOps__Bug__LinkToTestCase` | `true` | "Tested By" link to the test case |
| `AzureDevOps__Bug__AdditionalFields__<Field>` | – | Custom required fields of your bug template |
| `Reporting__Enabled` / `RenderHtml` | `true` / `true` | Create the report / the HTML |
| `Reporting__Team` / `Reporting__Logo` | *(empty)* | Team name and logo in the report header |
| `Reporting__OutputDir` / `DataDir` | `TestResults/reporting-labs` / `TestResults/reporting-labs-data` | Report folders |
| `Reporting__HistoryFile` / `HistoryKeep` | `reporting-labs.history.json` / `30` | Trend history |
| `Reporting__EmbedAttachments` / `EmbedLimitBytes` | `true` / `2097152` | Screenshots inside the report |
| `Reporting__Open` | `never` | Open the report after the run: never / always / on-failure |
| `Reporting__Dimensions` | `[priority, severity, feature, owner]` | Breakdown charts |
| `Appium__AutoStart` | `true` | Start the project's Appium server when none answers |
| `Appium__ServerStartTimeoutSec` / `CommandTimeoutSec` | `60` / `180` | Server start / one command |
| `Appium__ElementTimeoutMs` | `15000` | Max wait for an element |
| `Appium__Profiles__<p>__newCommandTimeout` | `300` | Idle seconds before Appium ends the session |
| `Apis__<name>__TimeoutMs` | `30000` | API request timeout |
| `Apis__<name>__Headers__<Header>` | – | Default headers (tokens in `<env>.local.env`) |

### 5.8 Run controls: all in config

| What | Key | Default | Override | When it applies |
|---|---|---|---|---|
| Browser | `Browser__Name` (chromium/firefox/webkit), `Browser__Channel` (msedge/chrome) | chromium | env file, `.env`, `AF_Browser__Name` | run time |
| Headless or visible | `Browser__Headless` | true | env file, `.env`, `AF_Browser__Headless` | run time |
| Parallel workers | `Execution__Workers` | 4 | `.env`, `AF_Execution__Workers` | **build time** (`dotnet test` builds first; with `--no-build`, rebuild after changing) |
| Retry attempts | `Execution__RetryAttempts` | 3 | env file, `.env`, `AF_Execution__RetryAttempts`, tag `@Retry(n)` | run time |
| Screenshots | `Evidence__Screenshot` = Always / OnFailure / Never | Always | env file, `.env`, `AF_Evidence__Screenshot`, tag `@screenshots` (forces Always) | run time |
| Playwright trace | `Evidence__Trace` | OnFailure | env file, `.env`, `AF_Evidence__Trace` | run time |

Workers are read from `appsettings.env` / root `.env` / variables only (not from the environment files), because they are fixed when the project is built.

Code-level only (rarely changed): the parallel *scope* (`AssemblyInfo.cs`, `ParallelScope.Children`) and the tag that forces a
serial run (`reqnroll.json`, `nonparallel`). `reqnroll.json` → `NRetrySettings` just switches retry on for every scenario;
its `maxRetries` number is not used (the count comes from `Execution__RetryAttempts`).

---

## 6. Adopting the framework for a new team (checklist)

Follow these steps in order. Each one says exactly which file to touch.

### Step 1 – Get the code and prove the machine works
- [ ] Install the prerequisites (section 2).
- [ ] `npm install`, `dotnet build`, `dotnet test tests/Framework.Tests`. All samples should pass (mobile skipped).

### Step 2 – Name the project
- [ ] `tests/Framework.Tests/Config/appsettings.env` → `Reporting__Title` (e.g. `Payments – {env} regression`), `Reporting__ProjectName`, `Reporting__Team`, and optionally `Reporting__Logo` (a repo-relative image path or an https URL).
- [ ] `README.md` title, if you fork the repo.

### Step 3 – Create your environments
- [ ] For each environment (e.g. `qa`, `uat`, `staging`), create `Config/environments/<env>.env` with your `App__BaseUrl`, `Users__…`, `Apis__…`, environment-specific `Parameters__…` and optionally `AzureDevOps__TestPlanId` (5.4). Copying `demo.env` is the quickest start.
- [ ] Set the default environment: `appsettings.env` → `Environment=qa`.
- [ ] Each person creates `Config/environments/<env>.local.env` with the passwords (5.5). Share passwords through your team's vault, never through the repo.
- [ ] Delete `demo.env` and the demo suites once you no longer need them (Step 8).

### Step 4 – Point the web settings at your app
- [ ] Each page object holds its own path (`PagePath => "/login"`), including the login page.
- [ ] Agree with the developers how elements are identified (role/label, `id`, `data-testid`, `data-qa`...). Each page object picks the locator per element: `ByRole`, `ById`, `ByTestId` (`data-testid`) or `ByAttribute("data-qa", "save")`.
- [ ] Does your site block headless browsers, or need a specific browser? Put `Browser__Headless=false` in that environment's `.env` file, or `Browser__Channel=msedge`.
- [ ] Is the site slow? Raise `Timeouts__NavigationMs` / `Timeouts__DefaultMs` instead of adding sleeps.

### Step 5 – Write your first page, steps and feature
Follow section 7. A good first test is login → home page → logout, tagged `@smoke @priority:P1`.

### Step 6 – APIs (if you test APIs)
- [ ] Add each API to the env files: `Apis__orders__BaseUrl=...`.
- [ ] Add timeout and default headers in `appsettings.env`: `Apis__orders__TimeoutMs=30000`. Put tokens in `<env>.local.env`: `Apis__orders__Headers__Authorization=Bearer ...`.
- [ ] Create `Api/<Area>/<Name>Api.cs : BaseApi` with `ApiName => "orders"`, and JSON schemas in `Api/Schemas/`.

### Step 7 – Mobile / desktop apps (if you test native apps)
- [ ] Put your `.apk` / `.ipa` / simulator `.zip` in `apps/` (git-ignored; store the binary in an artifact feed or download it in CI).
- [ ] Update `appsettings.env` → `Appium__Profiles__android__app`, `__appWaitActivity`, …, or add a new profile.
- [ ] Desktop: set `Appium__Profiles__windows__app` to your app's AUMID (Store app) or the full `.exe` path.
- [ ] Create `Screens/<Area>/<Name>Screen.cs : BaseScreen`. Prefer accessibility ids, and ask the developers to set them.

### Step 8 – Remove the samples you don't need
Delete them as a set, so no orphan steps stay behind:

| Sample | Files |
|---|---|
| Web demo | `Features/Demo/`, `Pages/Demo/`, `StepDefinitions/Demo/`, `environments/demo.env` |
| API demo | `Features/Api/Posts.feature`, `Api/Posts/`, `Api/Schemas/post.schema.json`, `StepDefinitions/Api/PostsSteps.cs`, the `Apis__jsonplaceholder__…` lines in the config files. **Keep** `StepDefinitions/Api/ApiResponseSteps.cs` (generic response checks) |
| Desktop demo | `Features/Desktop/`, `Screens/Desktop/`, `StepDefinitions/Desktop/`, the `Appium__Profiles__windows__…` lines (or change them to your app) |
| Mobile demo | `Features/Mobile/`, `Screens/Mobile/`, `StepDefinitions/Mobile/`, `apps/*.apk`, the `Appium__Profiles__android/ios__app` values |

Never delete `Pages/Base`, `Screens/Base`, `Api/Base`, `Hooks`, `Support`, or anything in `src/Framework.Core`.

### Step 9 – Connect Azure DevOps
- [ ] `appsettings.env` → `AzureDevOps__OrganizationUrl`, `AzureDevOps__Project`, and the `AzureDevOps__Bug__…` lines (`AreaPath`, `IterationPath`, `AssignedTo`, `Tags`, `AdditionalFields` for any custom required fields of your bug template).
- [ ] Put `AzureDevOps__TestPlanId=` in each env file.
- [ ] Create a PAT and put it in `<env>.local.env` or the root `.env` (section 11).
- [ ] Tag scenarios with `@TC_<testCaseId>`.
- [ ] Do one trial run with `AF_AzureDevOps__Enabled=true`, and check that the run and its results appear under Test Plans → Runs.
- [ ] Then switch on bugs with `AzureDevOps__BugCreationEnabled=true`.

### Step 10 – Set up the pipeline
- [ ] Create the pipeline from `azure-pipelines.yml` (section 13).
- [ ] Update the `environment` parameter's `values` list to your environments.
- [ ] Add secret variables for passwords and `ADO_PAT`, mapped to `AF_` variables.
- [ ] Allow the pipeline to use `System.AccessToken`, or set `ADO_PAT`.

### Step 11 – Agree on team conventions
- [ ] Owner tag per team (`@owner:payments-qa`) and feature tags (`@feature:checkout`). These fill the report breakdowns.
- [ ] Priority tags (`@priority:P1..P4`). These map to the ADO bug priority.
- [ ] `@smoke` for the fast gate, `@regression` for the full suite.
- [ ] Every new generic action goes into the shared actions class, never into a page (section 7.1).

---

## 7. Writing tests

### 7.1 Page Object Model rules (all test types)

1. A page / screen / API class holds **private locators (or endpoints) and its own flows**. It inherits `BasePage`, `BaseScreen` or `BaseApi`, and does every action through `Actions`.
2. **Generic actions live only in the shared class**:
   - `CommonActions` for web;
   - `AppActions` for mobile and desktop;
   - `ApiActions` for REST.

   Need "drag and drop" or "assert row count"? Add it there once, and every test of that kind can use it.
3. Step definitions receive pages, screens or API objects by constructor injection and call their methods. Steps contain no locators, waits or HTTP calls.
4. Data that changes per environment (users, ids, URLs) never goes in a feature or in code. It goes in `environments/<env>.env` (`Settings.User`, `Settings.Parameter`).

### 7.2 Web test – the three files

**Page** `Pages/Checkout/CartPage.cs`:

```csharp
public sealed class CartPage(CommonActions actions, FrameworkSettings settings) : BasePage(actions, settings)
{
    private ILocator CheckoutButton => Actions.ByTestId("checkout");
    private ILocator Items          => Actions.Locate(".cart_item");

    protected override string PagePath => "/cart.html";
    protected override ILocator LoadedIndicator => CheckoutButton;

    public Task CheckoutAsync() => Actions.ClickAsync(CheckoutButton, "Checkout");
    public Task ShouldHaveItemsAsync(int count) => Actions.ShouldHaveCountAsync(Items, count, "Cart items");
}
```

**Steps** `StepDefinitions/Checkout/CartSteps.cs`:

```csharp
[Binding]
public sealed class CartSteps(CartPage cart)
{
    [Then("the cart should contain {int} item(s)")]
    public Task ThenCartHas(int count) => cart.ShouldHaveItemsAsync(count);

    [When("I check out")]
    public Task WhenICheckOut() => cart.CheckoutAsync();
}
```

**Feature** `Features/Checkout/Cart.feature`:

```gherkin
@ui @feature:checkout @owner:payments-qa
Feature: Cart

  @TC_123456 @priority:P1 @smoke
  Scenario: Checkout from a cart with one item
    Given I am on the demo shop login page
    When I log in to the demo shop as the "standard" user
    ...
    Then the cart should contain 1 item
```

`CommonActions` covers:
- **locators**: `Locate`, `ByRole`, `ByLabel`, `ByText`, `ByPlaceholder`, `ByTestId` (`data-testid`), `ByAttribute(attribute, value)`, `ById`;
- **navigation**;
- **click / fill / type / select / check / upload / dialogs / new tab**;
- **reads**;
- **waits**: visible, hidden, URL, network idle, response;
- **assertions**: visible, hidden, text, value, enabled, checked, count, attribute, URL, title.

Assertions retry until `Timeouts:ExpectMs`, so don't add sleeps.

### 7.3 Mobile / desktop test

```csharp
public sealed class LoginScreen(AppActions actions, FrameworkSettings settings) : BaseScreen(actions, settings)
{
    private By Username => Actions.ByAccessibilityId("username");
    private By Password => Actions.ByAccessibilityId("password");
    private By Login    => Actions.ByAccessibilityId("login");

    public void LoginAs(string user)
    {
        var u = Settings.User(user);
        Actions.Type(Username, u.Username, "Username");
        Actions.Type(Password, u.Password, "Password", secret: true);
        Actions.Tap(Login, "Login");
    }
}
```

- Tag the feature `@mobile` or `@desktop`. Tag it `@nonparallel` too when there is only one device or desktop.
- `AppActions` offers:
  - **locators**: `ByAccessibilityId`, `ById`, `ByName`, `ByClassName`, `ByXPath`, `ByAndroidText`;
  - **actions and waits**: `Tap`, `Type`, `Clear`, `GetText`, `GetAttribute`, `WaitForVisible/Hidden`, `HideKeyboard`, `Back`;
  - **assertions**: `ShouldBeVisible/Hidden`, `ShouldHaveText`, `ShouldContainText`.
- To find locators, open `page-source.xml` from a failed scenario's artifacts. Or use Appium Inspector on Android and iOS, and Accessibility Insights on Windows.

### 7.4 API test

```csharp
public sealed class OrdersApi(ApiActions actions) : BaseApi(actions)
{
    protected override string ApiName => "orders";
    public void GetOrder(int id) => Actions.Get(ApiName, $"/orders/{id}");
    public void CreateOrder(Order o) => Actions.Post(ApiName, "/orders", o);
}
```

- Tag the feature `@api`, so no browser is started.
- Reusable response steps already exist in `StepDefinitions/Api/ApiResponseSteps.cs`:
  - status;
  - field equals / not empty (JSON path);
  - item count;
  - a field in every item;
  - schema;
  - response time;
  - header.
- In code you can also use `Actions.Json<T>(path)`, `Actions.As<T>()`, `Actions.Save("id", "$.id")` (keeps a value for later steps) and `Actions.Last` (any other RestAssured check).
- Every request and response is saved as `api-calls.txt` and attached to the report.

### 7.5 Test data

- **Test data lives in the feature file**: inputs and expected results are written in the steps or in an `Examples:` table, so a reader sees them:
  ```gherkin
  Then I should see the login error "Sorry, this user has been locked out."
  ```
- Environment details only in `environments/<env>.env`: users (`Users__…`) and values that differ per environment (`Parameters__…`).
- Unique per run (safe in parallel): `TestDataGenerator.UniqueName("order")` and `TestDataGenerator.UniqueEmail()`.
- Never share mutable data between scenarios. They run in parallel, in any order.

---

## 8. Tags reference

| Tag | Effect |
|---|---|
| `@ui` (or no type tag) | Web scenario: a browser context and a page are created |
| `@api` | API scenario: no browser; `ApiActions` is available |
| `@mobile` | Appium session with `Appium__MobileProfile`; runs when an emulator/phone is connected or `Appium__ServerUrl` is a device cloud; skipped otherwise |
| `@desktop` | Appium session with `Appium__DesktopProfile`; runs on Windows (macOS for a Mac profile); skipped otherwise |
| `@screenshots` | Forces a screenshot after every step for this feature/scenario; otherwise `Evidence__Screenshot` decides |
| `@nonparallel` | The feature/scenario runs alone (not in parallel with others) |
| `@Retry(n)` | Overrides the total attempts for this feature/scenario (`@Retry(1)` = no retry) |
| `@TC_<id>` | Links to an ADO test case: results and bugs go to it |
| `@priority:P1..P4` | Report breakdown + ADO bug priority |
| `@owner:<team>`, `@feature:<area>`, `@severity:<x>` | Report breakdowns (`Reporting__Dimensions`) |
| `@smoke`, `@regression`, any other tag | Becomes an NUnit category, so you can filter: `--filter "Category=smoke"` |
| `@app:<name>` | Runs only when the environment's `App__Name` equals `<name>` (for repos that test several apps) |

---

## 9. Running tests

```powershell
dotnet test tests/Framework.Tests                                        # everything for the current env
dotnet test tests/Framework.Tests --filter "Category=smoke"              # by tag
dotnet test tests/Framework.Tests --filter "Category=api|Category=ui"    # OR
dotnet test tests/Framework.Tests --filter "Category=login&Category=P1"  # AND
dotnet test tests/Framework.Tests --filter "Name~Checkout"               # by scenario method name
$env:AF_Execution__Workers='6'; dotnet test tests/Framework.Tests       # more workers (or Execution__Workers in config)
$env:TEST_ENV='qa'; dotnet test tests/Framework.Tests                    # other environment
```

**Parallel.** Scenarios run in parallel: `Execution__Workers` (4 by default).
- Each scenario gets its own browser context. Browsers are pooled, one per worker.
- `@nonparallel` scenarios run alone.

**Retry.** Every failed scenario is retried: `Execution__RetryAttempts` (3 attempts in total by default).
- Each attempt starts fresh, with its own evidence.
- After the run, the attempts are grouped per scenario:

| Final outcome | Report | ADO result | ADO bug |
|---|---|---|---|
| Passed first time | passed | Passed | – |
| Failed, then passed | **flaky** (each attempt shown) | Passed + comment "Flaky: passed on attempt n" | none |
| Failed every attempt | failed (each attempt shown) | Failed | one bug |

ADO results and bugs are sent once, at the end of the run.

---

## 10. Evidence and reports

| Output | Where |
|---|---|
| HTML report (reporting-labs) | `TestResults/reporting-labs/index.html` |
| Raw report data | `TestResults/reporting-labs-data/report.json` |
| Per-scenario evidence | `TestResults/artifacts/<scenario>_<time>_<id>/`: screenshots (`01_<step>.png`…), `trace.zip` (web), `page-source.xml` (mobile/desktop on failure), `api-calls.txt` (API) |
| TRX results (Azure Pipelines Tests tab) | `TestResults/trx/` |
| Appium server log | `TestResults/appium.log` |
| Emulator log | `TestResults/emulator.log` |
| Run history (trends) | `reporting-labs.history.json` (cache it in CI to keep trends) |

- Open a Playwright trace at https://trace.playwright.dev.
- Re-render the report without re-running the tests: `npm run report`.
- Report title, project, team and logo: `Reporting__…` in `appsettings.env`.

---

## 11. Azure DevOps integration

There are **two independent connections**, and they authenticate differently.

### 11.1 The framework's own connection: results, bugs, AdoSync (uses a PAT)

| What | Where |
|---|---|
| Organization URL, project | `appsettings.env` → `AzureDevOps__OrganizationUrl`, `AzureDevOps__Project` |
| Test plan | `AzureDevOps__TestPlanId`, ideally per env file |
| Switches | `AzureDevOps__Enabled` (publish results), `AzureDevOps__BugCreationEnabled` (create bugs) – both `false` by default |
| Result mode | `AzureDevOps__ResultMode`: `TestRun` (a run per execution, results with attachments) or `TestPoint` (only sets the point outcome) |
| Bug fields | `AzureDevOps__Bug__AreaPath`, `IterationPath`, `AssignedTo`, `Tags`, `Priority`, `Severity`, `SkipIfOpenDuplicate`, `LinkToTestCase`, `AdditionalFields__<Field>` |
| **PAT** | `AzureDevOps__Pat=` in `Config/environments/<env>.local.env` or the root `.env`, or env `AF_AzureDevOps__Pat`. In Azure Pipelines `SYSTEM_ACCESSTOKEN` is used automatically when no PAT is set |

**Creating the PAT:**
1. In ADO, go to User settings → Personal access tokens → New token.
2. Choose your organization.
3. Set the scopes **Work Items: Read & write** and **Test Management: Read & write**.
4. Set an expiry (e.g. 90 days) and put a reminder in the calendar.

**How results flow:**
1. Each scenario tagged `@TC_<id>` is matched to its test point in the plan. The suite is found automatically.
2. At the end of the run, `TestRun` mode creates one ADO test run with one result per scenario: outcome, error, duration, and screenshots/trace attached.
3. Each final failure creates a bug: `[Automation][ENV] Feature: Scenario failed`, with:
   - repro steps;
   - the error;
   - a screenshot;
   - priority from `@priority`;
   - a "Tested By" link to the test case.

   If an open bug with the same title exists, a comment is added to it instead of a duplicate.
4. ADO errors are logged and never change a test result.

**Trial run:**

```powershell
$env:AF_AzureDevOps__Enabled='true'
$env:AF_AzureDevOps__TestPlanId='<plan id>'
dotnet test tests/Framework.Tests --filter "Category=smoke"
# then: ADO → Test Plans → Runs. Once that works, also set AF_AzureDevOps__BugCreationEnabled=true
```

**Importing test cases as feature files (AdoSync CLI, uses the same PAT):**

```powershell
dotnet run --project tools/AdoSync -- --test-case 123456 123457 --feature "Checkout"
dotnet run --project tools/AdoSync -- --suite <planId>:<suiteId>
```

This writes draft features to `tests/Framework.Tests/Features/Imported/`, with `@TC_` and priority tags. Review the wording
and reuse existing steps before you commit.

### 11.2 MCP connection: Claude Code reads ADO and writes the tests (uses your Microsoft sign-in)

- `.mcp.json` registers:
  - the official Azure DevOps MCP server (`npx -y @azure-devops/mcp <org>`);
  - the Playwright MCP server.
- Change the organization name in `.mcp.json` (`"your-org"`) to your own.
- **Authentication:** it doesn't use the PAT. The first time a tool is used, it opens a browser and signs you in with your Microsoft (Entra) account. You get the same permissions as in the ADO web UI.
- **Use:**
  1. Open Claude Code in the repo folder and approve the `ado` server (check it with `/mcp`).
  2. Ask: *"automate ADO test case 123456"*.
  3. The `ado-to-reqnroll` agent (`.claude/agents/ado-to-reqnroll.md`) reads the case and reuses existing steps.
  4. It writes the feature, steps and page objects following the POM rules, uses the Playwright MCP to check locators on the live page, and runs the test.
- MCP is only for **creating** tests. Test runs and CI never use it.

---

## 12. Mobile and desktop (Appium)

### 12.1 How it works

1. `npm install` installs Appium 3.9.1 plus the drivers into the project: NovaWindows 1.5.0 (Windows) and UiAutomator2 8.7.3 (Android). For iOS, run `npm run appium:ios` (XCUITest 12.22.8).

   These versions are **pinned together**. Newer UiAutomator2/XCUITest releases need Appium 4, which the Windows driver does not support yet.
2. When a `@mobile` or `@desktop` scenario runs and nothing answers on `Appium__ServerUrl`, the framework starts the project's Appium server. It stops it after the run (log: `TestResults/appium.log`).

   If `Appium__ServerUrl` points at a server that is already running (a grid or a cloud hub), that server is used instead.
3. Each target is a **capability profile**: `Appium__Profiles__<profile>__<capability>=value` in `appsettings.env`.
   - Keys are written without the `appium:` prefix; the framework adds it.
   - `"true"` and numbers become typed values.
   - A relative `app` path is resolved from the repo root.

```bash
Appium__ServerUrl=http://127.0.0.1:4723
# @mobile / @desktop switch themselves on: connected device (or cloud) / Windows
Appium__MobileProfile=android          # or ios
Appium__DesktopProfile=windows

Appium__Profiles__android__platformName=Android
Appium__Profiles__android__automationName=UiAutomator2
Appium__Profiles__android__deviceName=Android Emulator
Appium__Profiles__android__app=apps/my-app.apk
Appium__Profiles__android__appWaitActivity=com.mycompany.*
Appium__Profiles__android__autoGrantPermissions=true

Appium__Profiles__windows__platformName=Windows
Appium__Profiles__windows__automationName=NovaWindows
Appium__Profiles__windows__app=C:\Program Files\MyApp\MyApp.exe
```

### 12.2 Android, step by step

1. Install the SDK packages (section 2). On Windows, `sdkmanager.bat` splits arguments on `;`, so use a package file:
   ```powershell
   "build-tools;34.0.0" | Set-Content pkgs.txt
   & "$env:LOCALAPPDATA\Android\Sdk\cmdline-tools\latest\bin\sdkmanager.bat" --package_file=pkgs.txt
   ```
2. Create an AVD in Android Studio's Device Manager, or with `avdmanager create avd -n Pixel_6_API_34 -k "system-images;android-34;google_apis;x86_64" -d pixel_6`.
3. Run:
   ```powershell
   .\scripts\start-android-emulator.ps1 -RunTests     # or: npm run test:mobile
   ```
   The script:
   - sets `ANDROID_HOME` and `JAVA_HOME`;
   - checks the SDK packages, the AVD and free memory;
   - starts the emulator, or uses a phone that is already connected;
   - waits for boot and runs the `@mobile` tests.

   Options:
   - `-Persist` saves the environment variables for your user;
   - `-Headless` runs without a window;
   - `-Avd <name>` picks a different emulator;
   - leave out `-RunTests` to only start the emulator.
4. **Real phone:** turn on Developer options → USB debugging, connect it, and accept the prompt. `adb devices` must list it. Then run the same script; it uses the phone.

### 12.3 Desktop (Windows)

- The sample drives Windows Calculator. To use your own app, set `Appium__Profiles__windows__app` to its `.exe` path, or to its AUMID for Store apps (`Get-StartApps` lists them).
- Locate controls by AutomationId with `Actions.ByAccessibilityId(...)`. Find the ids with Accessibility Insights for Windows, or in `page-source.xml`.
- Desktop tests need an **unlocked, logged-in desktop**, and they should be `@nonparallel`. In CI, use a Microsoft-hosted Windows agent, or a self-hosted agent running interactively (not as a service).

---

## 13. CI pipeline (Azure Pipelines)

`azure-pipelines.yml`:
- **parameters:** `environment`, `filter`, `workers`, ADO publish on/off, bug creation on/off;
- **steps:** install .NET and Node, `npm ci`, build, `dotnet test`, publish TRX, publish the report as a build artifact.

Setup:
1. In ADO, go to Pipelines → New pipeline → choose the repo → "Existing Azure Pipelines YAML file" → `/azure-pipelines.yml`.
2. Edit `parameters.environment.values` to list your environments (e.g. `[qa, uat]`). The `workers` and `retryAttempts` parameters are empty by default, so config decides; a value overrides it for that run.
3. Add secret variables (Pipeline → Edit → Variables, or a Variable group), then map them to `AF_` variables in the test step's `env:` block:
   ```yaml
   env:
     AF_Users__admin__Password: $(ADMIN_PASSWORD)
     AF_AzureDevOps__Pat: $(ADO_PAT)            # optional
     SYSTEM_ACCESSTOKEN: $(System.AccessToken)  # used when no PAT
   ```
4. If you use `System.AccessToken` for ADO publishing, give the project's build service account the **Test Management** and **Work Items** permissions.
5. Cache `reporting-labs.history.json` (Cache task) to keep trends across runs.
6. Choose the agent for what you run:
   - web and API: any agent;
   - desktop: Windows with an interactive session;
   - mobile: a device cloud (section 16), or a self-hosted agent with an emulator.

---

## 14. Troubleshooting

| Symptom | Cause / fix |
|---|---|
| `App__BaseUrl is empty` | The env file has no `App__BaseUrl=` line, or `TEST_ENV` names a missing env |
| `Environment 'x' has no file ...` | Create `Config/environments/x.env` |
| `Password for user 'admin' is not set` | Add `Users__admin__Password=` to `environments/<env>.local.env` or the root `.env` |
| A value is cut short | A ` #` starts a comment: put the value in quotes |
| Site returns 403 / blank page headless | The site blocks headless browsers. Put `Browser__Headless=false` in that env's file, or ask infra to allow-list the agents |
| Navigation timeouts in parallel but fine alone | The server is slow under load: lower `Execution__Workers`, or raise `Timeouts__NavigationMs` |
| Test passes on retry → "flaky" in the report | A timing issue. Wait for the right element/response instead of the page; check the trace of the failed attempt |
| `Appium is not installed` | Run `npm install` in the repo root |
| `Could not find 'aapt2.exe'` | Install Android build-tools: `build-tools;34.0.0` |
| `Insufficient RAM free for launching emulator` | Close programs (about 2.5 GB free is needed), or enlarge the Windows page file |
| `App file '...' not found` | Put the app in `apps/` (see `apps/README.md`) or fix `Appium__Profiles__<p>__app` |
| Mobile tests show "skipped" | No emulator/phone is connected (the skip reason says so). Start it: `scripts\start-android-emulator.ps1`, check `adb devices` |
| Desktop tests fail on CI | The agent runs as a service with no desktop. Use an interactive agent |
| ADO publishing does nothing | `AzureDevOps__Enabled=false`, or the PAT/org/project is missing (a warning is logged), or there is no `@TC_` tag |
| Report not updated | Check `Reporting__Enabled`, and that `npm install` was run (reporting-labs renders the HTML) |
| Changed worker count has no effect | Workers apply at build time: run `dotnet test` without `--no-build` (or rebuild) |

---

## 15. Known gaps

| # | Gap | Impact | What is needed |
|---|---|---|---|
| 1 | **ADO integration not yet tried against a real organization** | Publishing, bugs and AdoSync are unit-tested with a fake server only | A PAT, a test plan id, and one trial run (11.1) |
| 2 | **Pipeline never run on a real agent** | Unknown agent-specific issues | Create the pipeline, run once with `filter=Category=api` |
| 3 | **Mobile in CI** | Hosted agents have no emulator; local emulators need ~2.5 GB of RAM | A device cloud (section 16) or a self-hosted agent with an emulator |
| 4 | **iOS / macOS untested** | Profiles exist but were never run | A Mac with Xcode; a signed `.ipa` for real devices |
| 5 | **Only Chromium has been run** | Firefox/WebKit/Edge are configured but untested | Run once with `AF_Browser__Name=firefox` / `webkit` / `AF_Browser__Channel=msedge` |
| 6 | **No API auth example** | The sample API is public | Add a token/OAuth flow when the first real API needs it (header in secrets, or a token step in a `BaseApi` subclass) |
| 7 | **No test-data / database layer** | Data setup must be done through UI/API | Add a data helper (API seeding, or a DB client with credentials in secrets) |
| 8 | **Repository not under source control yet** | No history, no PRs | `git init`, push to ADO Repos, protect `main` with a PR build |
| 9 | **Desktop tests need an interactive desktop** | Can't run on service-mode agents | An interactive self-hosted Windows agent, or a Microsoft-hosted Windows agent |

---

## 16. Mobile on real devices with BrowserStack: gap analysis

BrowserStack **App Automate** runs Appium tests on real Android and iOS phones in the cloud. It removes the emulator memory
problem, gives real devices and iOS without a Mac, and works from any CI agent.

The framework is already partly ready:
- `Appium__ServerUrl` accepts a remote hub;
- the session is created against whatever URL is configured;
- an `app` value with `://` (BrowserStack's `bs://<id>`) is passed through unchanged.

**It is not ready to use as is.** These are the gaps, from blocking to nice-to-have:

| # | Gap | Why it matters | Change needed |
|---|---|---|---|
| B1 | **Credentials** | BrowserStack needs a username + access key on every session | Simplest: put them in the hub URL, kept in a git-ignored file: `Appium__ServerUrl=https://<user>:<key>@hub-cloud.browserstack.com/wd/hub` in `<env>.local.env` or `.env` (Selenium's .NET client turns the user info into basic auth; **verify on the first run**). Cleaner: add `Appium__Cloud__User` / `Appium__Cloud__Key` settings that `AppiumSession` puts in `bstack:options` |
| B2 | **Nested vendor capabilities (`bstack:options`)** | BrowserStack's options (`projectName`, `buildName`, `sessionName`, `deviceName`, `osVersion`, `appiumVersion`, `local`, `networkLogs`, `video`…) go in one nested object. Today a profile is a flat list of capabilities, and `:` inside a key name means a new config level, so `bstack:options` can't be written as one capability | **Code change in `AppiumSession.BuildOptions`**: read a dedicated `Appium__Cloud__…` section and send it as `options.AddAdditionalOption("bstack:options", dict)` |
| B3 | **App upload** | The `.apk`/`.ipa` must first be uploaded; BrowserStack returns `bs://<id>` | A pipeline/script step: `curl -u "user:key" -X POST "https://api-cloud.browserstack.com/app-automate/upload" -F "file=@apps/my-app.apk"`, then pass the id with `AF_Appium__Profiles__browserstack-android__app=bs://...` (pipeline variable). Optionally upload once with a `custom_id` and reuse it |
| B4 | **Pass/fail status on the BrowserStack dashboard** | Without it every session shows "completed", not passed/failed | In `AppiumSession.FinishAsync`, when the server is BrowserStack, call `ExecuteScript("browserstack_executor: {\"action\":\"setSessionStatus\",\"arguments\":{\"status\":\"failed\",\"reason\":\"...\"}}")` |
| B5 | **Session/build names** | Sessions should show the scenario name and one build per CI run | Set `sessionName` = scenario title and `buildName` = `{env}-{date}` or `$(Build.BuildNumber)` in `bstack:options` (needs B2) |
| B6 | **Parallel devices** | `@nonparallel` on mobile features is right for one local emulator, but wastes cloud parallel slots | Make serial mobile execution config-driven (drop `@nonparallel` from mobile features when `Appium__ServerUrl` is a cloud), and cap workers at the plan's parallel limit |
| B7 | **Links to video/logs in the report** | Debugging cloud failures needs the session video | After the session, read the session id (`Driver.SessionId`), build the dashboard URL, and add it as a report link/artifact |
| B8 | **iOS real devices** | The simulator `.zip` sample does not run on real iPhones | A signed `.ipa` (development/ad-hoc/enterprise) from the app team; set `platformName: iOS` + device/OS in the profile |
| B9 | **Apps behind VPN / internal APIs** | Cloud devices can't reach internal test environments | BrowserStack Local (the `BrowserStackLocal` binary or the Azure DevOps extension) + `"local": true` in `bstack:options`; check with network/security first |
| B10 | **Desktop (Windows) apps** | BrowserStack App Automate is mobile only | Desktop stays on local/self-hosted Windows agents |
| B11 | **Account and cost** | Licence per parallel session | A team or enterprise account, its access key stored as a pipeline secret, and the parallel-session limit agreed |

**What a BrowserStack profile would look like once B1–B2 are done (target design, not working yet):**

```bash
# appsettings.env (or an environment file used only for cloud runs)
Appium__ServerUrl=https://hub-cloud.browserstack.com/wd/hub
Appium__AutoStart=false             # a cloud ServerUrl makes @mobile run automatically
Appium__MobileProfile=browserstack-android

Appium__Profiles__browserstack-android__platformName=Android
Appium__Profiles__browserstack-android__automationName=UiAutomator2
Appium__Profiles__browserstack-android__deviceName=Samsung Galaxy S23
Appium__Profiles__browserstack-android__platformVersion=13.0
Appium__Profiles__browserstack-android__app=bs://<uploaded-app-id>

# new section (B1, B2, B5)
Appium__Cloud__Vendor=browserstack
Appium__Cloud__ProjectName=My App
Appium__Cloud__BuildName={env}-{date}
# User / Key in <env>.local.env, .env or pipeline secrets: Appium__Cloud__User=...  Appium__Cloud__Key=...
```

**Alternative to evaluate:** the BrowserStack .NET SDK (`browserstack.yml` + the `BrowserStack.TestAdapter` package).
It injects the credentials, capabilities, build names and session status for NUnit tests without framework code changes.
Check that it works with Reqnroll + NUnitRetry before you choose it.

**Estimated effort:**
- With an account in place, B1–B5 are about 1–2 days of framework work plus a pipeline step for B3.
- B6–B7 are about another day.
- B9 depends on network and security approval.

The same design also covers Sauce Labs (`sauce:options`) and LambdaTest (`lt:options`).

---

## 17. One-page checklist

**Visual guide:** [FRAMEWORK-GUIDE.html](FRAMEWORK-GUIDE.html) (open in a browser).

**Machine:** .NET 10 SDK · Node 20.19+ · Git · IDE + Reqnroll extension · (Android SDK + JDK 17 + AVD for mobile)

**Setup:** `npm install` → `dotnet build` → `dotnet test tests/Framework.Tests` → open `TestResults\reporting-labs\index.html`

**Make it yours:**
1. `appsettings.env` → `Reporting__` title, project, team, logo
2. `environments/<env>.env` → URL, users, APIs, parameters, test plan id (one per env)
3. `environments/<env>.local.env` → passwords, PAT (never committed)
4. `appsettings.env` → timeouts
5. Pages/Screens/Api objects + steps + features (POM; generic actions only in the shared actions classes)
6. `Appium__Profiles__…` → your app (mobile/desktop)
7. Delete the samples you don't need (section 6, step 8)
8. ADO: org/project/bug fields in `appsettings.env`, `@TC_` tags, PAT, trial run, then bugs on
9. Pipeline: environments list, secret variables → `AF_` env, `System.AccessToken` permissions
10. Team conventions: `@owner`, `@feature`, `@priority`, `@smoke`/`@regression`

**Controls at a glance:**

| I want to… | Do this |
|---|---|
| Switch environment | `$env:TEST_ENV='qa'` |
| Change a URL / user | `environments/<env>.env` |
| Change test data / expected text | the feature file |
| Watch the browser | `$env:AF_Browser__Headless='false'` |
| Screenshot every step | `Evidence__Screenshot=Always` (default) or tag `@screenshots` |
| More / fewer parallel workers | `Execution__Workers=6` in `appsettings.env` (or root `.env`) |
| Change retries | `Execution__RetryAttempts=` in `appsettings.env` or an env file, or tag `@Retry(n)` |
| Switch browser | `Browser__Name=firefox` / `Browser__Channel=msedge` |
| Screenshots only on failure | `Evidence__Screenshot=OnFailure` |
| Machine-specific settings | `.env` (copy `.env.example`) |
| Run one tag | `--filter "Category=smoke"` |
| Publish to ADO / create bugs | `AzureDevOps__Enabled=true` / `AzureDevOps__BugCreationEnabled=true` + PAT |
| Run mobile | `.\scripts\start-android-emulator.ps1 -RunTests` |
| Use a cloud device grid | `Appium__ServerUrl` + the BrowserStack work in section 16 |
