using Framework.Core.Config;
using Framework.Core.Utils;
using Framework.Tests.Pages.Base;
using Microsoft.Playwright;

namespace Framework.Tests.Pages.Demo;

/// <summary>Demo shop sign-in screen.</summary>
public sealed class DemoLoginPage(CommonActions actions, FrameworkSettings settings) : BasePage(actions, settings)
{
    // ── Locators ──────────────────────────────────────────────
    private ILocator UsernameInput => Actions.ByAttribute("data-test", "username");
    private ILocator PasswordInput => Actions.ByAttribute("data-test", "password");
    private ILocator LoginButton => Actions.ByAttribute("data-test", "login-button");
    private ILocator ErrorMessage => Actions.ByAttribute("data-test", "error");

    protected override string PagePath => "/";   // the login page is the site root
    protected override ILocator LoadedIndicator => LoginButton;

    // ── Page flows ────────────────────────────────────────────
    public async Task LoginAsync(string username, string password)
    {
        await Actions.FillAsync(UsernameInput, username, "Username");
        await Actions.FillAsync(PasswordInput, password, "Password", secret: true);
        await Actions.ClickAsync(LoginButton, "Login button");
    }

    /// <summary>Signs in with a user from the environment config (Users:{name}).</summary>
    public Task LoginAsAsync(string userName)
    {
        var user = Settings.User(userName);
        return LoginAsync(user.Username, user.Password);
    }

    public Task ShouldShowLoginButtonAsync() => Actions.ShouldBeVisibleAsync(LoginButton, "Login button");

    public Task ShouldShowErrorAsync(string expected) => Actions.ShouldContainTextAsync(ErrorMessage, expected, "Login error");
}
