using Framework.Core.Api;

namespace Framework.Tests.Api.Base;

/// <summary>
/// Parent of every API object - the REST counterpart of BasePage. An API object holds only its endpoints and payloads;
/// sending, logging and assertions come from <see cref="Actions"/>, the one shared ApiActions (RestAssured.Net) instance.
/// API objects are created by Reqnroll's DI.
/// </summary>
public abstract class BaseApi(ApiActions actions)
{
    protected ApiActions Actions { get; } = actions;

    /// <summary>Name of the API in config (Apis:&lt;name&gt;): base URL, headers and timeout come from there.</summary>
    protected abstract string ApiName { get; }
}
