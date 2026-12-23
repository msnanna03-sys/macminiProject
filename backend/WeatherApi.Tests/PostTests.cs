using System.Net;
using System.Net.Http.Json;

namespace WeatherApi.Tests;

public class PostTests
{
    [Fact]
    public async Task 기존_정적_글이_최신순으로_나온다()
    {
        using var app = new TestApp();
        var client = app.CreateClient();

        var posts = await client.GetFromJsonAsync<List<PostSummaryDto>>("/api/posts");
        Assert.Equal([2, 1], posts!.Select(p => p.Id));
        Assert.All(posts!, p => Assert.Equal(DateTimeKind.Utc, p.CreatedAt.Kind));
        Assert.StartsWith("이 블로그는", (await client.GetFromJsonAsync<PostDto>("/api/posts/1"))!.Content);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/posts/99")).StatusCode);
    }

    [Fact]
    public async Task 예전_DB에도_새_테이블이_생기고_기존_데이터가_남는다()
    {
        using var app = new TestApp();
        // 7단계까지의 DB 모양: Readings만 있고 Posts, VoiceMemos가 없다.
        app.Sql("""
            CREATE TABLE "Readings" ("Id" INTEGER NOT NULL CONSTRAINT "PK_Readings" PRIMARY KEY AUTOINCREMENT,
                "Metric" TEXT NOT NULL, "Value" REAL NOT NULL, "CollectedAt" TEXT NOT NULL);
            INSERT INTO "Readings" ("Metric", "Value", "CollectedAt") VALUES ('usd_krw', 1400, '2099-01-01 00:00:00');
            """);
        app.Ai.OnChat = _ => FakeAiServer.ReplyPost();
        var client = app.CreateClient();

        Assert.Equal(2, (await client.GetFromJsonAsync<List<PostSummaryDto>>("/api/posts"))!.Count);
        Assert.Single((await client.GetFromJsonAsync<List<ReadingDto>>("/api/history?metric=usd_krw"))!);
        var upload = await client.PostAsync("/api/voice-memo",
            new MultipartFormDataContent { { new StringContent("audio"), "file", "a.mp3" } });
        Assert.Equal(HttpStatusCode.Accepted, upload.StatusCode);
    }
}
