using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Conduit.Domain;
using Conduit.Features;
using Conduit.Features.Followers;
using Conduit.Features.Profiles;
using Conduit.Infrastructure;
using Xunit;

namespace Conduit.IntegrationTests.Features.Profiles;

public class WrittenArticlesCountTests : SliceFixture
{
    /// <summary>
    /// a profile reports the number of articles its author wrote, and no articles of other authors
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public async Task Profile_Reports_Only_Its_Own_Written_Articles_Count(int articleCount)
    {
        var db = GetDbContext();
        AddAuthorWithArticles(db, "author", articleCount);
        AddAuthorWithArticles(db, "other", 2);
        await db.SaveChangesAsync();

        var profile = await ReadProfile(db, "author", new StubCurrentUserAccessor(null));

        Assert.Equal(articleCount, profile.WrittenArticlesCount);
    }

    /// <summary>
    /// following and unfollowing return the same written articles count as the profile read
    /// </summary>
    [Fact]
    public async Task Follow_And_Unfollow_Responses_Report_Written_Articles_Count()
    {
        var db = GetDbContext();
        AddAuthorWithArticles(db, "author", 2);
        var fan = new Person { Username = "fan" };
        db.Add(fan);
        await db.SaveChangesAsync();
        var accessor = new StubCurrentUserAccessor("fan", fan.PersonId);
        var reader = new ProfileReader(db, accessor, new ConduitMapper());

        var followed = await new Add.QueryHandler(db, accessor, reader).Handle(
            new Add.Command("author"),
            default
        );
        Assert.True(followed.Profile.IsFollowed);
        Assert.Equal(2, followed.Profile.WrittenArticlesCount);

        var unfollowed = await new Delete.QueryHandler(db, accessor, reader).Handle(
            new Delete.Command("author"),
            default
        );
        Assert.False(unfollowed.Profile.IsFollowed);
        Assert.Equal(2, unfollowed.Profile.WrittenArticlesCount);
    }

    /// <summary>
    /// the profile endpoint returns the count, and article list authors omit the field
    /// </summary>
    [Fact]
    public async Task Profile_Endpoint_Returns_Count_And_Article_Authors_Omit_It()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();
        using var register = await client.PostAsync(
            "/api/users",
            Json(
                """{"user":{"username":"author","email":"author@example.com","password":"password"}}"""
            )
        );
        register.EnsureSuccessStatusCode();
        using var user = JsonDocument.Parse(await register.Content.ReadAsStringAsync());
        client.DefaultRequestHeaders.Add(
            "Authorization",
            "Token " + user.RootElement.GetProperty("user").GetProperty("token").GetString()
        );
        using var created = await client.PostAsync(
            "/api/articles",
            Json(
                """{"article":{"title":"title","description":"description","body":"body","tagList":["tag"]}}"""
            )
        );
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        using var profileResponse = await client.GetAsync("/api/profiles/author");
        profileResponse.EnsureSuccessStatusCode();
        using var profile = JsonDocument.Parse(await profileResponse.Content.ReadAsStringAsync());
        Assert.Equal(
            1,
            profile.RootElement.GetProperty("profile").GetProperty("writtenArticlesCount").GetInt32()
        );

        using var listResponse = await client.GetAsync("/api/articles");
        listResponse.EnsureSuccessStatusCode();
        using var list = JsonDocument.Parse(await listResponse.Content.ReadAsStringAsync());
        var article = Assert.Single(list.RootElement.GetProperty("articles").EnumerateArray());
        Assert.False(
            article.GetProperty("author").TryGetProperty("writtenArticlesCount", out _)
        );
    }

    private static StringContent Json(string value) =>
        new(value, Encoding.UTF8, "application/json");

    private static void AddAuthorWithArticles(ConduitContext db, string username, int articleCount)
    {
        var author = new Person { Username = username };
        db.Add(author);
        for (var i = 0; i < articleCount; i++)
        {
            db.Add(
                new Article
                {
                    Slug = $"{username}-{i}",
                    Title = $"{username} article {i}",
                    Author = author,
                }
            );
        }
    }

    private static async Task<Profile> ReadProfile(
        ConduitContext db,
        string username,
        ICurrentUserAccessor accessor
    )
    {
        var handler = new Details.QueryHandler(new ProfileReader(db, accessor, new ConduitMapper()));
        var envelope = await handler.Handle(new Details.Query(username), default);
        return envelope.Profile;
    }
}
