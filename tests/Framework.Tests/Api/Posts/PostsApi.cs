using Framework.Core.Api;
using Framework.Tests.Api.Base;

namespace Framework.Tests.Api.Posts;

/// <summary>/posts endpoints of the public sample REST API (Apis:jsonplaceholder).</summary>
public sealed class PostsApi(ApiActions actions) : BaseApi(actions)
{
    protected override string ApiName => "jsonplaceholder";

    public void GetPost(int id) => Actions.Get(ApiName, $"/posts/{id}");

    public void ListPostsOfUser(int userId) =>
        Actions.Get(ApiName, "/posts", new Dictionary<string, object> { ["userId"] = userId });

    public void CreatePost(string title, string body, int userId) =>
        Actions.Post(ApiName, "/posts", new Post { Title = title, Body = body, UserId = userId });

    public void UpdatePostTitle(int id, string title) =>
        Actions.Patch(ApiName, $"/posts/{id}", new { title });

    public void DeletePost(int id) => Actions.Delete(ApiName, $"/posts/{id}");
}

/// <summary>Request/response model of a post.</summary>
public sealed class Post
{
    [Newtonsoft.Json.JsonProperty("id", NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
    public int? Id { get; set; }

    [Newtonsoft.Json.JsonProperty("userId")]
    public int UserId { get; set; }

    [Newtonsoft.Json.JsonProperty("title")]
    public string Title { get; set; } = "";

    [Newtonsoft.Json.JsonProperty("body")]
    public string Body { get; set; } = "";
}
