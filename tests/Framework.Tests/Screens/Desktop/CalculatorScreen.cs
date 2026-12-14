using Framework.Core.Config;
using Framework.Core.Utils;
using Framework.Tests.Screens.Base;
using OpenQA.Selenium;

namespace Framework.Tests.Screens.Desktop;

/// <summary>Windows Calculator (sample desktop app). Locators are UI Automation AutomationIds.</summary>
public sealed class CalculatorScreen(AppActions actions, FrameworkSettings settings) : BaseScreen(actions, settings)
{
    // ── Locators ──────────────────────────────────────────────
    private By Display => Actions.ByAccessibilityId("CalculatorResults");
    private By ClearButton => Actions.ByAccessibilityId("clearButton");
    private By EqualsButton => Actions.ByAccessibilityId("equalButton");
    private By Digit(char digit) => Actions.ByAccessibilityId($"num{digit}Button");
    private By Operator(string op) => Actions.ByAccessibilityId(op switch
    {
        "+" => "plusButton",
        "-" or "−" => "minusButton",
        "*" or "×" or "x" => "multiplyButton",
        "/" or "÷" => "divideButton",
        _ => throw new ArgumentException($"Unknown operator '{op}'. Use + - * /."),
    });

    protected override By LoadedIndicator => Display;

    // ── Screen flows ──────────────────────────────────────────
    public void Clear() => Actions.Tap(ClearButton, "C");

    public void EnterNumber(long number)
    {
        foreach (var digit in number.ToString()) Actions.Tap(Digit(digit), digit.ToString());
    }

    public void Calculate(long left, string op, long right)
    {
        Clear();
        EnterNumber(left);
        Actions.Tap(Operator(op), op);
        EnterNumber(right);
        Actions.Tap(EqualsButton, "=");
    }

    /// <summary>The display announces its value as "Display is 15" (UI Automation name); compared exactly.</summary>
    public void ShouldShow(string expected) =>
        Actions.ShouldHaveText(Display, $"Display is {expected}", "Calculator display");
}
