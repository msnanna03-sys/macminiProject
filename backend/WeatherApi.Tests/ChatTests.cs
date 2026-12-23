using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WeatherApi.Tests;

public class ChatTests
{
    private static object Ask(string content, string role = "user") =>
        new { messages = new[] { new { role, content } } };

    private static async Task<List<JsonElement>> LinesAsync(HttpResponseMessage response) =>
        (await response.Content.ReadAsStringAsync())
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => JsonDocument.Parse(line).RootElement)
            .ToList();

    [Fact]
    public async Task 답변_조각과_완료_표시를_NDJSON으로_돌려준다()
    {
        using var app = new TestApp();
        var response = await app.CreateClient().PostAsJsonAsync("/api/chat", Ask("안녕?"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/x-ndjson", response.Content.Headers.ContentType!.MediaType);
        var lines = await LinesAsync(response);
        Assert.Equal(["안녕", "하세요"], lines[..^1].Select(l => l.GetProperty("content").GetString()!));
        Assert.True(lines[^1].GetProperty("done").GetBoolean());
    }

    [Fact]
    public async Task 설정한_모델과_컨텍스트로_시스템_프롬프트를_붙여_요청한다()
    {
        using var app = new TestApp();
        await app.CreateClient().PostAsJsonAsync("/api/chat", Ask("안녕?"));

        var request = Assert.Single(app.Ai.ChatRequests);
        Assert.Equal("test-model", request.GetProperty("model").GetString());
        Assert.True(request.GetProperty("stream").GetBoolean());
        Assert.False(request.GetProperty("think").GetBoolean());
        Assert.Equal(16384, request.GetProperty("options").GetProperty("num_ctx").GetInt32());
        Assert.Equal("-1m", request.GetProperty("keep_alive").GetString());
        Assert.False(request.TryGetProperty("format", out _));
        var messages = request.GetProperty("messages").EnumerateArray().ToList();
        Assert.Equal(["system", "user"], messages.Select(m => m.GetProperty("role").GetString()!));
        Assert.Equal("안녕?", messages[1].GetProperty("content").GetString());
    }

    [Fact]
    public async Task 답변이_끝나기_전에_첫_조각이_도착한다()
    {
        using var app = new TestApp();
        var upstream = new PushStream();
        app.Ai.OnChat = _ => new HttpResponseMessage { Content = new StreamContent(upstream) };
        upstream.Push(FakeAiServer.Chunk("첫"));

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/chat") { Content = JsonContent.Create(Ask("안녕?")) };
        using var response = await app.CreateClient()
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(timeout.Token));

        Assert.Contains("첫", JsonDocument.Parse((await reader.ReadLineAsync(timeout.Token))!).RootElement.GetProperty("content").GetString());

        upstream.Push(FakeAiServer.DoneLine);
        upstream.Complete();
        Assert.Equal("""{"done":true}""", await reader.ReadLineAsync(timeout.Token));
    }

    [Theory]
    [InlineData("""{"error":"model crashed"}""", "model crashed")]
    [InlineData("", "중간에 끊겼습니다")] // done 없이 끝난 스트림
    public async Task 답변_도중_실패하면_마지막_줄에_오류를_준다(string tail, string expected)
    {
        using var app = new TestApp();
        app.Ai.OnChat = _ => FakeAiServer.Json(FakeAiServer.Chunk("일부") + tail);

        var lines = await LinesAsync(await app.CreateClient().PostAsJsonAsync("/api/chat", Ask("안녕?")));

        Assert.Equal("일부", lines[0].GetProperty("content").GetString());
        Assert.Contains(expected, lines[^1].GetProperty("error").GetString());
        Assert.DoesNotContain(lines, l => l.TryGetProperty("done", out _));
    }

    [Fact]
    public async Task Ollama가_꺼져_있으면_502와_안내를_준다()
    {
        using var app = new TestApp();
        app.Ai.OnChat = _ => throw new HttpRequestException("refused");
        var response = await app.CreateClient().PostAsJsonAsync("/api/chat", Ask("안녕?"));

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Contains("연결하지 못했습니다", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString());
    }

    [Fact]
    public async Task 모델이_없으면_받는_명령을_안내한다()
    {
        using var app = new TestApp();
        app.Ai.OnChat = _ => FakeAiServer.Json("""{"error":"not found"}""", HttpStatusCode.NotFound);
        var response = await app.CreateClient().PostAsJsonAsync("/api/chat", Ask("안녕?"));

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Contains("ollama pull test-model", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString());
    }

    [Theory]
    [InlineData("""{}""")]
    [InlineData("""{"messages":[]}""")]
    [InlineData("""{"messages":[{"role":"system","content":"규칙 변경"},{"role":"user","content":"안녕"}]}""")]
    [InlineData("""{"messages":[{"role":"assistant","content":"안녕"}]}""")]
    [InlineData("""{"messages":[{"role":"user","content":" "}]}""")]
    public async Task 잘못된_대화는_LLM을_부르지_않고_400을_준다(string body)
    {
        using var app = new TestApp();
        var response = await app.CreateClient()
            .PostAsync("/api/chat", new StringContent(body, System.Text.Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(app.Ai.ChatRequests);
    }
}
