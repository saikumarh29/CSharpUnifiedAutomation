using Framework.Core.Api;
using Reqnroll;

namespace Framework.Tests.StepDefinitions.Api;

/// <summary>Generic checks on the last API response, usable by every API feature.</summary>
[Binding]
public sealed class ApiResponseSteps(ApiActions api)
{
    [Then("the response status should be {int}")]
    public void ThenTheStatusShouldBe(int status) => api.ShouldHaveStatus(status);

    [Then("the response field {string} should be {string}")]
    public void ThenTheFieldShouldBe(string path, string expected) => api.ShouldHaveJson(path, expected);

    [Then("the response field {string} should not be empty")]
    public void ThenTheFieldShouldNotBeEmpty(string path) => api.ShouldHaveJsonNotEmpty(path);

    [Then("the response should contain {int} items")]
    public void ThenTheResponseShouldContainItems(int count) => api.ShouldHaveCount("$", count);

    [Then("every item should have {string} equal to {string}")]
    public void ThenEveryItemShouldHave(string field, string expected) => api.ShouldHaveInEveryItem("$", field, expected);

    /// <summary>Schema files live in Api/Schemas/&lt;name&gt;.schema.json.</summary>
    [Then("the response should match the {string} schema")]
    public void ThenTheResponseShouldMatchTheSchema(string name) => api.ShouldMatchSchema($"Api/Schemas/{name}.schema.json");

    [Then("the response time should be under {int} ms")]
    public void ThenTheResponseTimeShouldBeUnder(int ms) => api.ShouldRespondWithin(ms);

    [Then("the response header {string} should be {string}")]
    public void ThenTheHeaderShouldBe(string header, string expected) => api.ShouldHaveHeader(header, expected);
}
