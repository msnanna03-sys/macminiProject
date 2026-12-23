using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WeatherApi.Tests;

public class CollectedDataApiTests
{
    private static Reading Reading(string metric, double value, double hoursAgo) =>
        new() { Metric = metric, Value = value, CollectedAt = DateTime.UtcNow.AddHours(-hoursAgo) };

    private static Headline Headline(string title, DateTime? publishedAt, DateTime collectedAt) =>
        new() { Title = title, Url = $"https://news.test/{title}", PublishedAt = publishedAt, CollectedAt = collectedAt };

    [Fact]
    public async Task 히스토리는_기본_24시간의_해당_지표만_오래된_순으로_돌려준다()
    {
        using var api = new ApiFactory();
        await api.SeedAsync(
            Reading(Metrics.HomeTemperature, 22, hoursAgo: 1),
            Reading(Metrics.HomeTemperature, 21, hoursAgo: 5),
            Reading(Metrics.HomeTemperature, 20, hoursAgo: 30),
            Reading(Metrics.UsdKrw, 1400, hoursAgo: 1));

        var result = await api.CreateClient().GetFromJsonAsync<List<ReadingDto>>("/api/history?metric=home_temperature");

        Assert.Equal([21, 22], result!.Select(r => r.Value));
    }

    [Fact]
    public async Task 히스토리_조회_기간을_hours로_늘릴_수_있다()
    {
        using var api = new ApiFactory();
        await api.SeedAsync(Reading(Metrics.UsdKrw, 1390, hoursAgo: 30), Reading(Metrics.UsdKrw, 1400, hoursAgo: 1));

        var result = await api.CreateClient().GetFromJsonAsync<List<ReadingDto>>("/api/history?metric=usd_krw&hours=48");

        Assert.Equal([1390, 1400], result!.Select(r => r.Value));
    }

    [Fact]
    public async Task 히스토리_시각은_UTC로_표시된다()
    {
        using var api = new ApiFactory();
        await api.SeedAsync(Reading(Metrics.UsdKrw, 1400, hoursAgo: 1));

        var result = await api.CreateClient().GetFromJsonAsync<JsonElement>("/api/history?metric=usd_krw");

        Assert.EndsWith("Z", result[0].GetProperty("collectedAt").GetString());
    }

    [Fact]
    public async Task metric이_없으면_400을_돌려준다()
    {
        using var api = new ApiFactory();

        var response = await api.CreateClient().GetAsync("/api/history");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task 뉴스는_발행일_최신순이고_발행일이_없으면_수집일을_쓴다()
    {
        using var api = new ApiFactory();
        var now = DateTime.UtcNow;
        await api.SeedAsync(
            Headline("old", now.AddHours(-3), now),
            Headline("no-date", null, now.AddHours(-2)),
            Headline("new", now.AddHours(-1), now));

        var result = await api.CreateClient().GetFromJsonAsync<List<HeadlineDto>>("/api/news");

        Assert.Equal(["new", "no-date", "old"], result!.Select(h => h.Title));
        Assert.Null(result![1].PublishedAt);
        Assert.Equal(DateTimeKind.Utc, result[0].PublishedAt!.Value.Kind);
    }

    [Theory]
    [InlineData("", 20)]
    [InlineData("?limit=5", 5)]
    [InlineData("?limit=0", 1)]
    [InlineData("?limit=1000", 100)]
    public async Task 뉴스_개수는_1에서_100_사이로_제한된다(string query, int expected)
    {
        using var api = new ApiFactory();
        var now = DateTime.UtcNow;
        await api.SeedAsync([.. Enumerable.Range(0, 105).Select(i => Headline($"n{i}", now.AddMinutes(-i), now))]);

        var result = await api.CreateClient().GetFromJsonAsync<List<HeadlineDto>>("/api/news" + query);

        Assert.Equal(expected, result!.Count);
    }
}
