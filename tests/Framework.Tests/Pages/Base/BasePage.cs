using Framework.Core.Config;
using Framework.Core.Utils;
using Microsoft.Playwright;

namespace Framework.Tests.Pages.Base;

/// <summary>
/// Parent of every page object. A page holds only its locators and page-specific flows;
/// every generic action (click, fill, type, select, waits, assertions) comes from <see cref="Actions"/>,
/// the one shared CommonActions instance, so nothing is duplicated across pages.
/// Pages are created by Reqnroll's DI: just ask for them in a step class constructor.
/// </summary>
public abstract class BasePage
{
    protected BasePage(CommonActions actions, FrameworkSettings settings)
    {
        Actions = actions;
        Settings = settings;
    }

    /// <summary>Shared reusable actions and assertions.</summary>
    protected CommonActions Actions { get; }

    protected FrameworkSettings Settings { get; }

    protected IPage Page => Actions.Page;

    /// <summary>Path of the page relative to App:BaseUrl, or null when it has no direct URL.</summary>
    protected virtual string? PagePath => null;

    /// <summary>The element that proves the page has loaded.</summary>
    protected abstract ILocator LoadedIndicator { get; }

    public virtual async Task OpenAsync()
    {
        if (PagePath is null) throw new InvalidOperationException($"{GetType().Name} cannot be opened directly; navigate to it.");
        await Actions.NavigateAsync(PagePath);
        await WaitUntilLoadedAsync();
    }

    public Task WaitUntilLoadedAsync() => Actions.WaitForVisibleAsync(LoadedIndicator);

    public Task ShouldBeDisplayedAsync() => Actions.ShouldBeVisibleAsync(LoadedIndicator, $"{GetType().Name} loaded");

    public Task<bool> IsDisplayedAsync(int timeoutMs = 3000) => Actions.IsVisibleAsync(LoadedIndicator, timeoutMs);
}
