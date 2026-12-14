using Framework.Tests.Screens.Desktop;
using Reqnroll;

namespace Framework.Tests.StepDefinitions.Desktop;

/// <summary>Desktop sample (Windows Calculator). Steps only call the screen object.</summary>
[Binding]
public sealed class CalculatorSteps(CalculatorScreen calculator)
{
    [Given("the calculator is open")]
    public void GivenTheCalculatorIsOpen()
    {
        calculator.WaitUntilLoaded();
        calculator.Clear();
    }

    [When("I calculate {int} {word} {int}")]
    public void WhenICalculate(int left, string op, int right) => calculator.Calculate(left, op, right);

    [When("I enter the number {int}")]
    public void WhenIEnterTheNumber(int number) => calculator.EnterNumber(number);

    [When("I clear the calculator")]
    public void WhenIClearTheCalculator() => calculator.Clear();

    [Then("the calculator should show {string}")]
    public void ThenTheCalculatorShouldShow(string expected) => calculator.ShouldShow(expected);
}
