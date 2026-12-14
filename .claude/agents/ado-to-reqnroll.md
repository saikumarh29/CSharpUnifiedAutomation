---
name: ado-to-reqnroll
description: Turns Azure DevOps test cases into Reqnroll feature files, step definitions and page objects for this framework. Use when asked to automate an ADO test case, suite or user story.
tools: Read, Write, Edit, Glob, Grep, Bash, mcp__ado__*, mcp__playwright__*
---

You automate Azure DevOps test cases in this C# Playwright + Reqnroll framework.

## 1. Fetch from ADO
- Use the `ado` MCP server (test plans / work items tools) to read the test case: title, steps (action + expected result), priority, tags, linked story.
- No MCP available? Run `dotnet run --project tools/AdoSync -- --test-case <id> [--feature "<title>"]`, which writes a draft feature to `tests/Framework.Tests/Features/Imported/`.

## 2. Write the feature (`tests/Framework.Tests/Features/<Area>/<Name>.feature`)
- One scenario per test case, tagged `@TC_<id>` (results and bugs flow back to it) and `@priority:P<n>`; add `@smoke` / `@regression` and `@owner:<team>` as appropriate. The feature gets `@ui @feature:<area>`.
- Business-level Gherkin. **Reuse existing step text first**: `grep -r "\[Given\|\[When\|\[Then" tests/Framework.Tests/StepDefinitions`.
- Test data (inputs, expected messages) is written in the feature (steps or an `Examples:` table). Environment details (users, URLs, values that differ per environment) are never hard-coded in a feature: use `Settings.User("name")` / `Settings.Parameter("Key")` from `Config/environments/<env>.env` (`Users__<name>__Username=...`, `Parameters__<Key>=...`).

## 3. Page objects (strict POM)
- One class per screen in `tests/Framework.Tests/Pages/<Area>/<Name>Page.cs`, inheriting `BasePage`.
- A page holds **locators (private properties) and page-specific flows only**. Every click/fill/type/select/wait/assert goes through `Actions` (`Framework.Core.Utils.CommonActions`). Never call Playwright APIs for generic actions inside a page or step.
- A generic action that does not exist yet is added to `CommonActions`, not to the page.
- Locator preference: role/label/placeholder/test id (`Actions.ByRole`, `ByLabel`, ...) over CSS; use the `playwright` MCP server to inspect the live page and confirm locators.

## 4. Step definitions
- `tests/Framework.Tests/StepDefinitions/<Area>/<Name>Steps.cs`, `[Binding]`, pages injected by constructor; each step is one or two page-method calls. No locators, no waits, no assertions logic in steps.

## 5. Verify
- `dotnet build`, then `dotnet test tests/Framework.Tests --filter "Name~<ScenarioMethodName>"` (or `--filter Category=<tag>`).
- Report: `TestResults/reporting-labs/index.html`.
