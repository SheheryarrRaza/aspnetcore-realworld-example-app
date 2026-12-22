using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Conduit.Domain;
using Conduit.Features.Articles;
using Xunit;

namespace Conduit.IntegrationTests.Features.Articles;

public class WordCountTests : SliceFixture
{
    [Theory]
    [InlineData(null, 0)]
    [InlineData("", 0)]
    [InlineData(" \n\t ", 0)]
    [InlineData("word", 1)]
    [InlineData("  one   two\n\nthree\tfour  ", 4)]
    public void WordCount_Counts_Whitespace_Separated_Words(string? body, int expected)
    {
        var article = new Article { Body = body };

        Assert.Equal(expected, article.WordCount);
    }

    [Fact]
    public async Task Details_Reports_Zero_Word_Count_For_Empty_Body()
    {
        var author = new Person { Username = "author" };
        var db = GetDbContext();
        db.Add(new Article { Slug = "empty", Body = "", Author = author });
        await db.SaveChangesAsync();

        var details = await new Details.QueryHandler(
            db,
            new StubCurrentUserAccessor("author", author.PersonId)
        ).Handle(new Details.Query("empty"), CancellationToken.None);

        Assert.Equal(0, details.Article.WordCount);
    }

    [Fact]
    public async Task Get_Article_Returns_Word_Count_And_List_Items_Omit_It()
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
                """{"article":{"title":"Word count","description":"description","body":"  one   two\nthree\t\n\n four  "}}"""
            )
        );
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        using var detail = await client.GetAsync("/api/articles/word-count");
        detail.EnsureSuccessStatusCode();
        using var detailDocument = JsonDocument.Parse(await detail.Content.ReadAsStringAsync());
        var article = detailDocument.RootElement.GetProperty("article");
        Assert.Equal(4, article.GetProperty("wordCount").GetInt32());

        using var list = await client.GetAsync("/api/articles");
        list.EnsureSuccessStatusCode();
        using var listDocument = JsonDocument.Parse(await list.Content.ReadAsStringAsync());
        var item = Assert.Single(listDocument.RootElement.GetProperty("articles").EnumerateArray());
        Assert.False(item.TryGetProperty("wordCount", out _));
    }

    private static StringContent Json(string value) =>
        new(value, Encoding.UTF8, "application/json");
}
