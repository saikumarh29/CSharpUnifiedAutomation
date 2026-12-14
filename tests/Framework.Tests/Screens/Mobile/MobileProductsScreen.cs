using Framework.Core.Config;
using Framework.Core.Utils;
using Framework.Tests.Screens.Base;
using OpenQA.Selenium;

namespace Framework.Tests.Screens.Mobile;

/// <summary>Product list of the sample shop app, shown after login.</summary>
public sealed class MobileProductsScreen(AppActions actions, FrameworkSettings settings) : BaseScreen(actions, settings)
{
    // ── Locators ──────────────────────────────────────────────
    private By ProductList => Actions.ByAccessibilityId("test-PRODUCTS");
    private By MenuButton => Actions.ByAccessibilityId("test-Menu");
    private By LogoutItem => Actions.ByAccessibilityId("test-LOGOUT");

    protected override By LoadedIndicator => ProductList;

    // ── Screen flows ──────────────────────────────────────────
    public void Logout()
    {
        Actions.Tap(MenuButton, "Menu");
        Actions.Tap(LogoutItem, "Logout");
    }
}
