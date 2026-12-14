using System.Text.RegularExpressions;
using Framework.Core.Config;
using Framework.Core.Logging;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Framework.Core.Utils;

/// <summary>
/// The ONE place for reusable UI actions and assertions. Every page object gets it through BasePage.Actions,
/// so pages contain only locators and page-specific flows, and nothing here is re-implemented in a page or step.
/// Every method accepts either a CSS/Playwright selector string or an ILocator, logs what it does,
/// and relies on Playwright's auto-waiting (no fixed sleeps).
/// Need a new generic action? Add it here, not in a page.
/// </summary>
public sealed class CommonActions
{
    private readonly IPage _page;
    private readonly FrameworkSettings _settings;

    public CommonActions(IPage page, FrameworkSettings settings)
    {
        _page = page;
        _settings = settings;
    }

    public IPage Page => _page;

    // ───────────────────────────── Locators ─────────────────────────────

    public ILocator Locate(string selector) => _page.Locator(selector);
    public ILocator ByRole(AriaRole role, string name, bool exact = true) =>
        _page.GetByRole(role, new PageGetByRoleOptions { Name = name, Exact = exact });
    public ILocator ByLabel(string label, bool exact = true) => _page.GetByLabel(label, new PageGetByLabelOptions { Exact = exact });
    public ILocator ByText(string text, bool exact = true) => _page.GetByText(text, new PageGetByTextOptions { Exact = exact });
    public ILocator ByPlaceholder(string text) => _page.GetByPlaceholder(text);
    /// <summary>Element whose data-testid attribute is <paramref name="id"/> (the common standard).</summary>
    public ILocator ByTestId(string id) => _page.GetByTestId(id);
    /// <summary>Element with any attribute and value, chosen per locator: ByAttribute("data-qa", "save"), ByAttribute("name", "email").</summary>
    public ILocator ByAttribute(string attribute, string value) => _page.Locator($"[{attribute}=\"{value.Replace("\"", "\\\"")}\"]");
    /// <summary>Element by its id attribute: ById("username").</summary>
    public ILocator ById(string id) => ByAttribute("id", id);

    // ───────────────────────────── Navigation ─────────────────────────────

    /// <summary>Opens a path relative to App:BaseUrl ("/login") or an absolute URL.</summary>
    public async Task NavigateAsync(string pathOrUrl)
    {
        var url = pathOrUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase) || pathOrUrl.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
            ? pathOrUrl
            : _settings.App.BaseUrl.TrimEnd('/') + "/" + pathOrUrl.TrimStart('/');
        Log.Info($"Navigate to {url}");
        await _page.GotoAsync(url, new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
    }

    public Task ReloadAsync() => _page.ReloadAsync();
    public Task GoBackAsync() => _page.GoBackAsync();
    public string CurrentUrl => _page.Url;
    public Task<string> TitleAsync() => _page.TitleAsync();

    // ───────────────────────────── Interaction ─────────────────────────────

    public Task ClickAsync(string selector, string? name = null) => ClickAsync(Locate(selector), name ?? selector);

    public async Task ClickAsync(ILocator locator, string? name = null)
    {
        Log.Info($"Click {Describe(locator, name)}");
        await locator.ClickAsync();
    }

    public async Task DoubleClickAsync(ILocator locator, string? name = null)
    {
        Log.Info($"Double-click {Describe(locator, name)}");
        await locator.DblClickAsync();
    }

    public async Task HoverAsync(ILocator locator, string? name = null)
    {
        Log.Info($"Hover {Describe(locator, name)}");
        await locator.HoverAsync();
    }

    /// <summary>Clears the field and sets its value in one go (fast; the usual choice).</summary>
    public Task FillAsync(string selector, string value, string? name = null, bool secret = false) =>
        FillAsync(Locate(selector), value, name ?? selector, secret);

    public async Task FillAsync(ILocator locator, string value, string? name = null, bool secret = false)
    {
        Log.Info($"Fill {Describe(locator, name)} with {(secret ? "******" : $"'{value}'")}");
        await locator.FillAsync(value);
    }

    /// <summary>Types key by key, for fields that react to each keystroke (search-as-you-type, masks).</summary>
    public Task TypeAsync(string selector, string value, string? name = null, int delayMs = 30, bool secret = false) =>
        TypeAsync(Locate(selector), value, name ?? selector, delayMs, secret);

    public async Task TypeAsync(ILocator locator, string value, string? name = null, int delayMs = 30, bool secret = false)
    {
        Log.Info($"Type into {Describe(locator, name)}: {(secret ? "******" : $"'{value}'")}");
        await locator.ClearAsync();
        await locator.PressSequentiallyAsync(value, new LocatorPressSequentiallyOptions { Delay = delayMs });
    }

    public async Task ClearAsync(ILocator locator, string? name = null)
    {
        Log.Info($"Clear {Describe(locator, name)}");
        await locator.ClearAsync();
    }

    public async Task PressAsync(ILocator locator, string key, string? name = null)
    {
        Log.Info($"Press {key} in {Describe(locator, name)}");
        await locator.PressAsync(key);
    }

    public Task PressKeyAsync(string key) => _page.Keyboard.PressAsync(key);

    public async Task SelectByLabelAsync(ILocator locator, string label, string? name = null)
    {
        Log.Info($"Select '{label}' in {Describe(locator, name)}");
        await locator.SelectOptionAsync(new SelectOptionValue { Label = label });
    }

    public async Task SelectByValueAsync(ILocator locator, string value, string? name = null)
    {
        Log.Info($"Select value '{value}' in {Describe(locator, name)}");
        await locator.SelectOptionAsync(new SelectOptionValue { Value = value });
    }

    public async Task SetCheckedAsync(ILocator locator, bool isChecked, string? name = null)
    {
        Log.Info($"{(isChecked ? "Check" : "Uncheck")} {Describe(locator, name)}");
        await locator.SetCheckedAsync(isChecked);
    }

    public async Task UploadFileAsync(ILocator locator, string filePath, string? name = null)
    {
        Log.Info($"Upload {filePath} to {Describe(locator, name)}");
        await locator.SetInputFilesAsync(filePath);
    }

    /// <summary>Clicks something that opens a new tab/window and returns the new page.</summary>
    public async Task<IPage> ClickAndSwitchToNewPageAsync(ILocator locator, string? name = null)
    {
        var popup = _page.Context.WaitForPageAsync();
        await ClickAsync(locator, name);
        var newPage = await popup;
        await newPage.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
        return newPage;
    }

    /// <summary>Accepts (or dismisses) the next JavaScript dialog the action triggers.</summary>
    public async Task<string> HandleDialogAsync(Func<Task> action, bool accept = true, string? promptText = null)
    {
        var message = "";
        void Handler(object? _, IDialog d)
        {
            message = d.Message;
            _ = accept ? d.AcceptAsync(promptText) : d.DismissAsync();
        }
        _page.Dialog += Handler;
        try { await action(); }
        finally { _page.Dialog -= Handler; }
        return message;
    }

    // ───────────────────────────── Read ─────────────────────────────

    public async Task<string> GetTextAsync(ILocator locator) => (await locator.InnerTextAsync()).Trim();
    public Task<string> GetValueAsync(ILocator locator) => locator.InputValueAsync();
    public Task<string?> GetAttributeAsync(ILocator locator, string attribute) => locator.GetAttributeAsync(attribute);
    public Task<int> CountAsync(ILocator locator) => locator.CountAsync();
    public async Task<IReadOnlyList<string>> GetAllTextsAsync(ILocator locator) =>
        (await locator.AllInnerTextsAsync()).Select(t => t.Trim()).ToList();

    /// <summary>True when the element is visible within the timeout; never throws (for optional UI such as banners).</summary>
    public async Task<bool> IsVisibleAsync(ILocator locator, int timeoutMs = 3000)
    {
        try
        {
            await locator.First.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = timeoutMs });
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    // ───────────────────────────── Waits ─────────────────────────────

    public Task WaitForVisibleAsync(ILocator locator, int? timeoutMs = null) =>
        locator.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = timeoutMs });

    public Task WaitForHiddenAsync(ILocator locator, int? timeoutMs = null) =>
        locator.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Hidden, Timeout = timeoutMs });

    public Task WaitForUrlAsync(string urlPartOrRegex) =>
        _page.WaitForURLAsync(new Regex(urlPartOrRegex, RegexOptions.IgnoreCase));

    public Task WaitForNetworkIdleAsync() => _page.WaitForLoadStateAsync(LoadState.NetworkIdle);

    /// <summary>Runs an action and waits for the matching API response (e.g. "/api/auth/token").</summary>
    public async Task<IResponse> WaitForResponseAsync(string urlPart, Func<Task> action)
    {
        var response = _page.WaitForResponseAsync(r => r.Url.Contains(urlPart, StringComparison.OrdinalIgnoreCase));
        await action();
        return await response;
    }

    // ───────────────────────────── Assertions ─────────────────────────────
    // Web-first assertions: they retry until the condition holds or Timeouts:ExpectMs passes.

    public async Task ShouldBeVisibleAsync(ILocator locator, string? name = null)
    {
        Log.Info($"Assert visible: {Describe(locator, name)}");
        await Expect(locator).ToBeVisibleAsync();
    }

    public async Task ShouldBeHiddenAsync(ILocator locator, string? name = null)
    {
        Log.Info($"Assert hidden: {Describe(locator, name)}");
        await Expect(locator).ToBeHiddenAsync();
    }

    public async Task ShouldHaveTextAsync(ILocator locator, string expected, string? name = null)
    {
        Log.Info($"Assert text of {Describe(locator, name)} is '{expected}'");
        await Expect(locator).ToHaveTextAsync(expected);
    }

    public async Task ShouldContainTextAsync(ILocator locator, string expected, string? name = null)
    {
        Log.Info($"Assert {Describe(locator, name)} contains '{expected}'");
        await Expect(locator).ToContainTextAsync(expected);
    }

    public async Task ShouldHaveValueAsync(ILocator locator, string expected, string? name = null)
    {
        Log.Info($"Assert value of {Describe(locator, name)} is '{expected}'");
        await Expect(locator).ToHaveValueAsync(expected);
    }

    public async Task ShouldBeEnabledAsync(ILocator locator, string? name = null)
    {
        Log.Info($"Assert enabled: {Describe(locator, name)}");
        await Expect(locator).ToBeEnabledAsync();
    }

    public async Task ShouldBeDisabledAsync(ILocator locator, string? name = null)
    {
        Log.Info($"Assert disabled: {Describe(locator, name)}");
        await Expect(locator).ToBeDisabledAsync();
    }

    public async Task ShouldBeCheckedAsync(ILocator locator, bool isChecked = true, string? name = null)
    {
        Log.Info($"Assert {(isChecked ? "checked" : "unchecked")}: {Describe(locator, name)}");
        await Expect(locator).ToBeCheckedAsync(new LocatorAssertionsToBeCheckedOptions { Checked = isChecked });
    }

    public async Task ShouldHaveCountAsync(ILocator locator, int count, string? name = null)
    {
        Log.Info($"Assert {Describe(locator, name)} count is {count}");
        await Expect(locator).ToHaveCountAsync(count);
    }

    public async Task ShouldHaveAttributeAsync(ILocator locator, string attribute, string value, string? name = null)
    {
        Log.Info($"Assert {Describe(locator, name)} has {attribute}='{value}'");
        await Expect(locator).ToHaveAttributeAsync(attribute, value);
    }

    public async Task ShouldHaveUrlContainingAsync(string urlPart)
    {
        Log.Info($"Assert URL contains '{urlPart}'");
        await Expect(_page).ToHaveURLAsync(new Regex(Regex.Escape(urlPart), RegexOptions.IgnoreCase));
    }

    public async Task ShouldHaveTitleAsync(string title)
    {
        Log.Info($"Assert page title is '{title}'");
        await Expect(_page).ToHaveTitleAsync(title);
    }

    /// <summary>Plain value check with a readable message, for data that is not on the page.</summary>
    public static void ShouldBeEqual<T>(T actual, T expected, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(actual, expected))
            throw new AssertionException($"{what}: expected '{expected}' but was '{actual}'.");
    }

    private static string Describe(ILocator locator, string? name) => name ?? locator.ToString() ?? "element";
}

public sealed class AssertionException(string message) : Exception(message);
