using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace WeatherApi.Tests;

public class CollectorWorkerTests
{
    private const string RateHost = "open.er-api.com";
    private const string FeedHost = "news.test/rss";

    private static string Feed(params string[] items) =>
        $"<rss><channel>{string.Concat(items)}</channel></rss>";

    private static string Item(string title, string url) =>
        $"<item><title>{title}</title><link>{url}</link><source>테스트신문</source><pubDate>Wed, 23 Dec 2026 09:00:00 +0900</pubDate></item>";

    [Fact]
    public async Task 실내_온도와_환율을_저장한다()
    {
        using var api = new ApiFactory();
        api.Http.Respond(RateHost, """{"rates":{"KRW":1400.5,"JPY":150}}""");

        await RunUntilAsync<CollectorWorker>(api, () => HasReadingAsync(api, Metrics.HomeTemperature));

        var rate = await api.QueryAsync(db => db.Readings.SingleAsync(r => r.Metric == Metrics.UsdKrw));
        Assert.Equal(1400.5, rate.Value);
    }

    [Theory]
    [InlineData(23, false)]
    [InlineData(25, true)]
    public async Task 환율은_마지막_수집_후_24시간이_지나야_다시_수집한다(int hoursAgo, bool collected)
    {
        using var api = new ApiFactory();
        api.Http.Respond(RateHost, """{"rates":{"KRW":1400}}""");
        await api.SeedAsync(new Reading
        {
            Metric = Metrics.UsdKrw, Value = 1390, CollectedAt = DateTime.UtcNow.AddHours(-hoursAgo),
        });

        await RunUntilAsync<CollectorWorker>(api, () => HasReadingAsync(api, Metrics.HomeTemperature));

        Assert.Equal(collected ? 1 : 0, api.Http.Requests.Count);
        Assert.Equal(collected ? 2 : 1, await api.QueryAsync(db => db.Readings.CountAsync(r => r.Metric == Metrics.UsdKrw)));
    }

    [Fact]
    public async Task 환율_수집이_실패해도_실내_온도는_저장한다()
    {
        using var api = new ApiFactory();
        api.Http.Fail(RateHost, HttpStatusCode.ServiceUnavailable);

        await RunUntilAsync<CollectorWorker>(api, () => HasReadingAsync(api, Metrics.HomeTemperature));

        Assert.False(await HasReadingAsync(api, Metrics.UsdKrw));
    }

    [Fact]
    public async Task 뉴스는_새_URL만_저장하고_빈_항목은_버린다()
    {
        using var api = new ApiFactory();
        await api.SeedAsync(new Headline { Title = "기존", Url = "https://a.test/1", CollectedAt = DateTime.UtcNow });
        api.Http.Respond(FeedHost, Feed(
            Item("기존 기사", "https://a.test/1"),
            Item("새 기사", "https://a.test/2"),
            Item("새 기사 중복", "https://a.test/2"),
            Item("", "https://a.test/3")), mediaType: "application/xml");

        await RunUntilAsync<NewsCollectorWorker>(api, () => api.QueryAsync(db => db.Headlines.AnyAsync(h => h.Url == "https://a.test/2")));

        var saved = await api.QueryAsync(db => db.Headlines.OrderBy(h => h.Url).ToListAsync());
        Assert.Equal(["기존", "새 기사"], saved.Select(h => h.Title));
        Assert.Equal("테스트신문", saved[1].Source);
        Assert.Equal(new DateTime(2026, 12, 23, 0, 0, 0), saved[1].PublishedAt);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "")]
    [InlineData(HttpStatusCode.OK, "<rss><깨진 XML")]
    public async Task 뉴스_피드가_잘못되면_경고만_남기고_워커는_계속_돈다(HttpStatusCode status, string body)
    {
        using var api = new ApiFactory();
        api.Http.Respond(FeedHost, body, status, "application/xml");
        var logger = new WarningCounter<NewsCollectorWorker>();

        await RunUntilAsync<NewsCollectorWorker>(api, () => Task.FromResult(logger.Warnings > 0), logger);

        Assert.Equal(0, await api.QueryAsync(db => db.Headlines.CountAsync()));
    }

    private static Task<bool> HasReadingAsync(ApiFactory api, string metric) =>
        api.QueryAsync(db => db.Readings.AnyAsync(r => r.Metric == metric));

    /// <summary>워커를 시작해 조건이 맞을 때까지 기다린 뒤 멈춘다. 워커가 먼저 죽으면 그 예외로 실패한다.</summary>
    private static async Task RunUntilAsync<TWorker>(ApiFactory api, Func<Task<bool>> done, params object[] args)
        where TWorker : BackgroundService
    {
        using var worker = ActivatorUtilities.CreateInstance<TWorker>(api.Services, args);
        await worker.StartAsync(CancellationToken.None);
        try
        {
            var deadline = DateTime.UtcNow.AddSeconds(15);
            while (!await done())
            {
                if (worker.ExecuteTask!.IsCompleted) await worker.ExecuteTask;
                Assert.True(DateTime.UtcNow < deadline, "워커가 제한 시간 안에 수집을 끝내지 못했습니다.");
                await Task.Delay(20);
            }

            Assert.False(worker.ExecuteTask!.IsCompleted, "워커가 다음 주기를 기다리지 않고 끝났습니다.");
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }
    }

    private class WarningCounter<T> : ILogger<T>
    {
        private int _warnings;

        public int Warnings => Volatile.Read(ref _warnings);

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? e, Func<TState, Exception?, string> format)
        {
            if (level == LogLevel.Warning) Interlocked.Increment(ref _warnings);
        }
    }
}
