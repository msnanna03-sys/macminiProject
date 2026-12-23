using System.Net;
using System.Net.Http.Json;

namespace WeatherApi.Tests;

public class WeatherApiTests
{
    private const string SeoulJson = """
        {"name":"Seoul","main":{"temp":21.5,"feels_like":20.1,"humidity":55},
         "wind":{"speed":3.2},"weather":[{"description":"맑음"}]}
        """;

    [Fact]
    public async Task 날씨를_조회하면_변환된_결과를_돌려준다()
    {
        using var api = new ApiFactory();
        api.Http.Respond("api.openweathermap.org", SeoulJson);

        var result = await api.CreateClient().GetFromJsonAsync<WeatherResult>("/api/weather?city=Seoul");

        Assert.Equal(new WeatherResult("Seoul", "맑음", 21.5, 20.1, 55, 3.2), result);
        Assert.Contains($"appid={ApiFactory.WeatherKey}", Assert.Single(api.Http.Requests).Uri.Query);
    }

    [Theory]
    [InlineData("/api/weather", "q=Seoul&")]
    [InlineData("/api/weather?city=New%20York%26x", "q=New%20York%26x&")]
    public async Task 도시는_기본값이_서울이고_이스케이프되어_전달된다(string path, string expectedQuery)
    {
        using var api = new ApiFactory();
        api.Http.Respond("api.openweathermap.org", SeoulJson);

        (await api.CreateClient().GetAsync(path)).EnsureSuccessStatusCode();

        Assert.Contains(expectedQuery, Assert.Single(api.Http.Requests).Uri.AbsoluteUri);
    }

    [Fact]
    public async Task API_키가_없으면_외부_호출_없이_500을_돌려준다()
    {
        using var api = new ApiFactory(("WEATHER_API_KEY", ""));

        var response = await api.CreateClient().GetAsync("/api/weather");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Contains("WEATHER_API_KEY", await response.Content.ReadAsStringAsync());
        Assert.Empty(api.Http.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Unauthorized, HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.InternalServerError, HttpStatusCode.BadGateway)]
    public async Task 외부_API_오류를_상태_코드로_변환하고_키를_노출하지_않는다(HttpStatusCode upstream, HttpStatusCode expected)
    {
        using var api = new ApiFactory();
        api.Http.Fail("api.openweathermap.org", upstream);

        var response = await api.CreateClient().GetAsync("/api/weather?city=Nowhere");

        Assert.Equal(expected, response.StatusCode);
        Assert.DoesNotContain(ApiFactory.WeatherKey, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task 외부_API에_연결하지_못하면_502를_돌려준다()
    {
        using var api = new ApiFactory();
        api.Http.FailConnection("api.openweathermap.org");

        var response = await api.CreateClient().GetAsync("/api/weather");

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
    }
}
