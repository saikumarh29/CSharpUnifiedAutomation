using Framework.Core.Config;
using Framework.Core.Utils;
using Framework.Tests.Pages.Base;
using Microsoft.Playwright;

namespace Framework.Tests.Pages.Demo;

/// <summary>Demo shop product list, shown after sign-in.</summary>
public sealed class DemoProductsPage(CommonActions actions, FrameworkSettings settings) : BasePage(actions, settings)
{
    // ── Locators ──────────────────────────────────────────────
    private ILocator PageTitle => Actions.ByAttribute("data-test", "title");
    private ILocator ProductList => Actions.ByAttribute("data-test", "inventory-list");
    private ILocator MenuButton => Actions.Locate("#react-burger-menu-btn");
    private ILocator LogoutLink => Actions.ByAttribute("data-test", "logout-sidebar-link");

    protected override ILocator LoadedIndicator => ProductList;

    // ── Page flows ────────────────────────────────────────────
    public async Task ShouldBeShownAsync()
    {
        await ShouldBeDisplayedAsync();
        await Actions.ShouldHaveTextAsync(PageTitle, "Products", "Page title");
    }

    public async Task LogoutAsync()
    {
        await Actions.ClickAsync(MenuButton, "Menu");
        await Actions.ClickAsync(LogoutLink, "Logout");
    }

    public Task ShouldNotBeShownAsync() => Actions.ShouldBeHiddenAsync(ProductList, "Product list");
}
