using Framework.Core.Config;
using Framework.Core.Utils;
using OpenQA.Selenium;

namespace Framework.Tests.Screens.Base;

/// <summary>
/// Parent of every native screen object (mobile and desktop apps, driven by Appium) - the counterpart of BasePage.
/// A screen holds only its locators and screen-specific flows; every generic action and assertion comes from
/// <see cref="Actions"/>, the one shared AppActions instance. Screens are created by Reqnroll's DI.
/// </summary>
public abstract class BaseScreen(AppActions actions, FrameworkSettings settings)
{
    /// <summary>Shared reusable native actions and assertions.</summary>
    protected AppActions Actions { get; } = actions;

    protected FrameworkSettings Settings { get; } = settings;

    /// <summary>The element that proves the screen is shown.</summary>
    protected abstract By LoadedIndicator { get; }

    public void WaitUntilLoaded() => Actions.WaitForVisible(LoadedIndicator, $"{GetType().Name} loaded");

    public void ShouldBeDisplayed() => Actions.ShouldBeVisible(LoadedIndicator, GetType().Name);

    public bool IsDisplayed() => Actions.IsVisible(LoadedIndicator);
}
