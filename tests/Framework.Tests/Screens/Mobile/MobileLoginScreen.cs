using Framework.Core.Config;
using Framework.Core.Utils;
using Framework.Tests.Screens.Base;
using OpenQA.Selenium;

namespace Framework.Tests.Screens.Mobile;

/// <summary>
/// Login screen of the sample shop app (Android and iOS). It uses accessibility ids,
/// so the same locators work on both platforms.
/// </summary>
public sealed class MobileLoginScreen(AppActions actions, FrameworkSettings settings) : BaseScreen(actions, settings)
{
    // ── Locators ──────────────────────────────────────────────
    private By UsernameInput => Actions.ByAccessibilityId("test-Username");
    private By PasswordInput => Actions.ByAccessibilityId("test-Password");
    private By LoginButton => Actions.ByAccessibilityId("test-LOGIN");
    private By ErrorMessage => Actions.ByAccessibilityId("test-Error message");

    protected override By LoadedIndicator => LoginButton;

    // ── Screen flows ──────────────────────────────────────────
    public void Login(string username, string password)
    {
        WaitUntilLoaded();
        Actions.Type(UsernameInput, username, "Username");
        Actions.Type(PasswordInput, password, "Password", secret: true);
        Actions.HideKeyboard();
        Actions.Tap(LoginButton, "Login");
    }

    /// <summary>Signs in with a user from the environment config (Users:{name}).</summary>
    public void LoginAs(string userName)
    {
        var user = Settings.User(userName);
        Login(user.Username, user.Password);
    }

    public void ShouldShowError(string expected) => Actions.ShouldContainText(ErrorMessage, expected, "Login error");
}
