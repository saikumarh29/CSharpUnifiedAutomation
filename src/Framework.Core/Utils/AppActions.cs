using Framework.Core.Config;
using Framework.Core.Logging;
using OpenQA.Selenium;
using OpenQA.Selenium.Appium;
using OpenQA.Selenium.Support.UI;

namespace Framework.Core.Utils;

/// <summary>
/// The ONE place for reusable native-app actions and assertions (Appium: Android, iOS, Windows, macOS),
/// the counterpart of CommonActions for web pages. Every screen object gets it through BaseScreen.Actions,
/// so screens hold only locators and screen-specific flows.
/// Every action waits for its element (Appium:ElementTimeoutMs) instead of sleeping, and logs what it does.
/// Need a new generic action? Add it here, not in a screen.
/// </summary>
public sealed class AppActions
{
    private readonly FrameworkSettings _settings;

    public AppActions(AppiumDriver driver, FrameworkSettings settings)
    {
        Driver = driver;
        _settings = settings;
    }

    public AppiumDriver Driver { get; }

    private TimeSpan Timeout => TimeSpan.FromMilliseconds(_settings.Appium.ElementTimeoutMs);

    // ───────────────────────────── Locators ─────────────────────────────
    // Prefer accessibility id: it is the same on Android (content-desc), iOS (accessibilityIdentifier) and Windows (AutomationId).

    public By ByAccessibilityId(string id) => MobileBy.AccessibilityId(id);
    public By ByName(string name) => MobileBy.Name(name);
    public By ById(string id) => MobileBy.Id(id);
    public By ByClassName(string className) => MobileBy.ClassName(className);
    public By ByXPath(string xpath) => By.XPath(xpath);
    /// <summary>Android only: text match through UiAutomator.</summary>
    public By ByAndroidText(string text) => MobileBy.AndroidUIAutomator($"new UiSelector().text(\"{text}\")");

    // ───────────────────────────── Find and wait ─────────────────────────────

    public IWebElement WaitForVisible(By locator, string? name = null) =>
        WaitFor(d => d.FindElements(locator).FirstOrDefault(SafeDisplayed), $"{Describe(locator, name)} to be visible");

    public void WaitForHidden(By locator, string? name = null) =>
        WaitUntil(d => d.FindElements(locator).All(e => !SafeDisplayed(e)), $"{Describe(locator, name)} to disappear");

    public bool IsVisible(By locator) => Driver.FindElements(locator).Any(SafeDisplayed);

    public int Count(By locator) => Driver.FindElements(locator).Count;

    // ───────────────────────────── Interaction ─────────────────────────────

    public void Tap(By locator, string? name = null)
    {
        Log.Info($"Tap {Describe(locator, name)}");
        Retry(() => WaitForVisible(locator, name).Click());
    }

    /// <summary>Clears the field, then types the text. secret: true keeps the value out of the log.</summary>
    public void Type(By locator, string text, string? name = null, bool secret = false)
    {
        Log.Info($"Type {(secret ? "******" : $"'{text}'")} into {Describe(locator, name)}");
        Retry(() =>
        {
            var element = WaitForVisible(locator, name);
            element.Clear();
            element.SendKeys(text);
        });
    }

    public void Clear(By locator, string? name = null) => Retry(() => WaitForVisible(locator, name).Clear());

    /// <summary>Visible text of the element; falls back to its children's text, then to its Name/label attribute.</summary>
    public string GetText(By locator, string? name = null) => TextOf(WaitForVisible(locator, name));

    public string? GetAttribute(By locator, string attribute, string? name = null) =>
        Attribute(WaitForVisible(locator, name), attribute);

    /// <summary>Hides the on-screen keyboard on mobile; does nothing where there is none.</summary>
    public void HideKeyboard()
    {
        try { Driver.HideKeyboard(); }
        catch (WebDriverException) { /* no keyboard shown, or a desktop app */ }
    }

    public void Back() => Driver.Navigate().Back();

    // ───────────────────────────── Assertions ─────────────────────────────
    // They retry until the condition holds or Appium:ElementTimeoutMs passes.

    public void ShouldBeVisible(By locator, string? name = null)
    {
        Log.Info($"Assert visible: {Describe(locator, name)}");
        WaitForVisible(locator, name);
    }

    public void ShouldBeHidden(By locator, string? name = null)
    {
        Log.Info($"Assert hidden: {Describe(locator, name)}");
        WaitForHidden(locator, name);
    }

    public void ShouldHaveText(By locator, string expected, string? name = null)
    {
        Log.Info($"Assert text of {Describe(locator, name)} is '{expected}'");
        WaitForText(locator, name, t => t == expected, $"text '{expected}'");
    }

    public void ShouldContainText(By locator, string expected, string? name = null)
    {
        Log.Info($"Assert {Describe(locator, name)} contains '{expected}'");
        WaitForText(locator, name, t => t.Contains(expected, StringComparison.Ordinal), $"text containing '{expected}'");
    }

    // ───────────────────────────── Internals ─────────────────────────────

    private void WaitForText(By locator, string? name, Func<string, bool> condition, string what)
    {
        var last = "";
        try
        {
            WaitUntil(_ => condition(last = GetTextNoWait(locator)), $"{Describe(locator, name)} to have {what}");
        }
        catch (WebDriverTimeoutException)
        {
            throw new AssertionException($"{Describe(locator, name)}: expected {what} but was '{last}'.");
        }
    }

    private string GetTextNoWait(By locator) =>
        Driver.FindElements(locator).FirstOrDefault(SafeDisplayed) is { } element ? TextOf(element) : "";

    private static string TextOf(IWebElement element)
    {
        var text = element.Text;
        if (string.IsNullOrWhiteSpace(text))
        {
            try { text = string.Join(" ", element.FindElements(By.XPath(".//*")).Select(e => e.Text).Where(t => !string.IsNullOrWhiteSpace(t))); }
            catch (WebDriverException) { /* some drivers cannot search children by xpath */ }
        }
        if (string.IsNullOrWhiteSpace(text)) text = Attribute(element, "Name") ?? Attribute(element, "label") ?? "";
        return text.Trim();
    }

    /// <summary>Waits until the condition returns an object (not null).</summary>
    private T WaitFor<T>(Func<IWebDriver, T?> condition, string what) where T : class => NewWait(what).Until(condition)!;

    /// <summary>Waits until the condition returns true.</summary>
    private void WaitUntil(Func<IWebDriver, bool> condition, string what) => NewWait(what).Until(condition);

    private WebDriverWait NewWait(string what)
    {
        var wait = new WebDriverWait(Driver, Timeout)
        {
            PollingInterval = TimeSpan.FromMilliseconds(250),
            Message = $"Timed out after {Timeout.TotalSeconds:0}s waiting for {what}",
        };
        wait.IgnoreExceptionTypes(typeof(NoSuchElementException), typeof(StaleElementReferenceException));
        return wait;
    }

    /// <summary>Retries once when the element went stale between finding and using it.</summary>
    private static void Retry(Action action)
    {
        try { action(); }
        catch (StaleElementReferenceException) { action(); }
    }

    private static bool SafeDisplayed(IWebElement element)
    {
        try { return element.Displayed; }
        catch (WebDriverException) { return false; }
    }

    private static string? Attribute(IWebElement element, string attribute)
    {
        try { return element.GetAttribute(attribute) is { Length: > 0 } v ? v : null; }
        catch (WebDriverException) { return null; }
    }

    private static string Describe(By locator, string? name) => name ?? locator.ToString();
}
