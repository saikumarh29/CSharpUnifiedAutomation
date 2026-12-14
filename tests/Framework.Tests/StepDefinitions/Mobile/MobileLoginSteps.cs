using Framework.Tests.Screens.Mobile;
using Reqnroll;

namespace Framework.Tests.StepDefinitions.Mobile;

/// <summary>Mobile sample (shop app on Android/iOS). Steps only call screen objects.</summary>
[Binding]
public sealed class MobileLoginSteps(MobileLoginScreen loginScreen, MobileProductsScreen productsScreen)
{
    [Given("the shop app is open on the login screen")]
    public void GivenTheShopAppIsOpen() => loginScreen.WaitUntilLoaded();

    [When("I log in to the shop app as the {string} user")]
    public void WhenILogInAs(string userName) => loginScreen.LoginAs(userName);

    [When("I log out of the shop app")]
    public void WhenILogOut() => productsScreen.Logout();

    [Then("the shop app should show the products screen")]
    public void ThenTheProductsScreenIsShown() => productsScreen.ShouldBeDisplayed();

    [Then("the shop app should show the login screen")]
    public void ThenTheLoginScreenIsShown() => loginScreen.ShouldBeDisplayed();

    /// <summary>The expected message is test data: it is written in the feature file.</summary>
    [Then("the shop app should show the login error {string}")]
    public void ThenTheLoginErrorIsShown(string message) => loginScreen.ShouldShowError(message);
}
