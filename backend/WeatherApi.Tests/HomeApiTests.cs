using System.Net.Http.Json;
using System.Text.Json;

namespace WeatherApi.Tests;

public class HomeApiTests
{
    private static ApiFactory WithHomeAssistant() => new(
        ("HOME_ASSISTANT_URL", "http://ha.test:8123/"),
        ("HOME_ASSISTANT_TOKEN", "test-ha-token"),
        ("HOME_ASSISTANT_LIGHT_ENTITY", "light.test"),
        ("HOME_ASSISTANT_TEMPERATURE_ENTITY", "sensor.test"));

    [Fact]
    public async Task HA_주소가_없으면_mock_조명이_상태를_기억한다()
    {
        using var api = new ApiFactory();
        var client = api.CreateClient();

        Assert.Equal(new LightState(false), await client.GetFromJsonAsync<LightState>("/api/home/light"));

        var response = await client.PostAsJsonAsync("/api/home/light", new { isOn = true });

        Assert.Equal(new LightState(true), await response.Content.ReadFromJsonAsync<LightState>());
        Assert.Equal(new LightState(true), await client.GetFromJsonAsync<LightState>("/api/home/light"));
        Assert.Empty(api.Http.Requests);
    }

    [Fact]
    public async Task HA_주소가_없으면_mock_온도는_21도에서_23도_사이다()
    {
        using var api = new ApiFactory();

        var result = await api.CreateClient().GetFromJsonAsync<TemperatureState>("/api/home/temperature");

        Assert.InRange(result!.Value, 21, 23);
        Assert.Equal("°C", result.Unit);
    }

    [Theory]
    [InlineData("on", true)]
    [InlineData("off", false)]
    [InlineData("unavailable", false)]
    public async Task HA_조명_상태를_토큰과_함께_조회한다(string state, bool expected)
    {
        using var api = WithHomeAssistant();
        api.Http.Respond("/api/states/light.test", $$"""{"state":"{{state}}"}""");

        var result = await api.CreateClient().GetFromJsonAsync<LightState>("/api/home/light");

        Assert.Equal(new LightState(expected), result);
        var sent = Assert.Single(api.Http.Requests);
        Assert.Equal("http://ha.test:8123/api/states/light.test", sent.Uri.AbsoluteUri);
        Assert.Equal("Bearer test-ha-token", sent.Authorization);
    }

    [Theory]
    [InlineData(true, "turn_on")]
    [InlineData(false, "turn_off")]
    public async Task 조명을_바꾸면_HA_서비스를_호출한다(bool isOn, string service)
    {
        using var api = WithHomeAssistant();
        api.Http.Respond("/api/services/light/", "[]");

        var response = await api.CreateClient().PostAsJsonAsync("/api/home/light", new { isOn });

        Assert.Equal(new LightState(isOn), await response.Content.ReadFromJsonAsync<LightState>());
        var sent = Assert.Single(api.Http.Requests);
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.EndsWith($"/api/services/light/{service}", sent.Uri.AbsolutePath);
        using var body = JsonDocument.Parse(sent.Body!);
        Assert.Equal("light.test", body.RootElement.GetProperty("entity_id").GetString());
    }

    [Fact]
    public async Task HA_온도_문자열과_단위를_변환한다()
    {
        using var api = WithHomeAssistant();
        api.Http.Respond("/api/states/sensor.test", """{"state":"71.6","attributes":{"unit_of_measurement":"°F"}}""");

        var result = await api.CreateClient().GetFromJsonAsync<TemperatureState>("/api/home/temperature");

        Assert.Equal(new TemperatureState(71.6, "°F"), result);
    }
}
