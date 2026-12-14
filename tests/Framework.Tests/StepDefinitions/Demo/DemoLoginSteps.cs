using Framework.Tests.Pages.Demo;
using Reqnroll;

namespace Framework.Tests.StepDefinitions.Demo;

/// <summary>Demo shop login steps. Steps only call page objects; no locators, waits or assertions here.</summary>
[Binding]
public sealed class DemoLoginSteps(DemoLoginPage loginPage, DemoProductsPage productsPage)
{
    [Given("I am on the demo shop login page")]
    public Task GivenIAmOnTheDemoShopLoginPage() => loginPage.OpenAsync();

    [When("I log in to the demo shop as the {string} user")]
    public Task WhenILogInAs(string userName) => loginPage.LoginAsAsync(userName);

    [When("I log in to the demo shop with username {string} and password {string}")]
    public Task WhenILogInWith(string username, string password) => loginPage.LoginAsync(username, password);

    [When("I log out of the demo shop")]
    public Task WhenILogOut() => productsPage.LogoutAsync();

    [Then("I should see the products page")]
    public Task ThenIShouldSeeTheProductsPage() => productsPage.ShouldBeShownAsync();

    [Then("I should be back on the demo shop login page")]
    public async Task ThenIShouldBeBackOnTheLoginPage()
    {
        await loginPage.ShouldShowLoginButtonAsync();
        await productsPage.ShouldNotBeShownAsync();
    }

    /// <summary>The expected message is test data: it is written in the feature file.</summary>
    [Then("I should see the login error {string}")]
    public Task ThenIShouldSeeTheLoginError(string message) => loginPage.ShouldShowErrorAsync(message);
}
