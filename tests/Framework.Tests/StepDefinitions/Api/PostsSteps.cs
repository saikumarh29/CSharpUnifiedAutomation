using Framework.Tests.Api.Posts;
using Reqnroll;

namespace Framework.Tests.StepDefinitions.Api;

/// <summary>Posts API sample. Steps only call the API object; checks are in ApiResponseSteps.</summary>
[Binding]
public sealed class PostsSteps(PostsApi posts)
{
    [When("I get post {int}")]
    public void WhenIGetPost(int id) => posts.GetPost(id);

    [When("I list the posts of user {int}")]
    public void WhenIListThePostsOfUser(int userId) => posts.ListPostsOfUser(userId);

    [When("I create a post titled {string} with body {string} for user {int}")]
    public void WhenICreateAPost(string title, string body, int userId) => posts.CreatePost(title, body, userId);

    [When("I change the title of post {int} to {string}")]
    public void WhenIChangeTheTitle(int id, string title) => posts.UpdatePostTitle(id, title);

    [When("I delete post {int}")]
    public void WhenIDeletePost(int id) => posts.DeletePost(id);
}
