using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace WeatherApi.Tests;

/// <summary>
/// 실제 앱을 메모리에서 띄운다. DB는 임시 SQLite 파일, 외부 HTTP는 <see cref="Http"/>로 대체하고
/// 수집 워커는 자동 시작하지 않는다(워커 테스트가 직접 실행한다).
/// </summary>
public class ApiFactory(params (string Key, string Value)[] settings) : WebApplicationFactory<Program>
{
    public const string WeatherKey = "test-weather-key";

    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"weatherapi-test-{Guid.NewGuid():N}.db");

    public FakeHttpHandler Http { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // 개발자 PC의 환경변수가 테스트에 섞이지 않도록 모두 명시한다.
        builder.UseSetting("ConnectionStrings:History", $"Data Source={_dbPath};Pooling=False");
        builder.UseSetting("WEATHER_API_KEY", WeatherKey);
        builder.UseSetting("HOME_ASSISTANT_URL", "");
        builder.UseSetting("RATE_INTERVAL_HOURS", "24");
        builder.UseSetting("NEWS_FEED_URL", "https://news.test/rss");
        foreach (var (key, value) in settings)
            builder.UseSetting(key, value);

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IHostedService>();
            services.ConfigureHttpClientDefaults(http => http.ConfigurePrimaryHttpMessageHandler(() => Http));
        });
    }

    public async Task SeedAsync(params object[] entities)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.AddRange(entities);
        await db.SaveChangesAsync();
    }

    public async Task<T> QueryAsync<T>(Func<AppDbContext, Task<T>> query)
    {
        using var scope = Services.CreateScope();
        return await query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) File.Delete(_dbPath);
    }
}
