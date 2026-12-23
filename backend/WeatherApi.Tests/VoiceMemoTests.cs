using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WeatherApi.Tests;

public class VoiceMemoTests
{
    private static MultipartFormDataContent Audio(string fileName = "memo.m4a", string body = "fake-audio") =>
        new() { { new StringContent(body), "file", fileName } };

    private static async Task<VoiceMemoDto> UploadAsync(HttpClient client)
    {
        var response = await client.PostAsync("/api/voice-memo", Audio());
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<VoiceMemoDto>())!;
    }

    private static async Task<VoiceMemoDto> WaitAsync(HttpClient client, int id)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (DateTime.UtcNow < deadline)
        {
            var memo = (await client.GetFromJsonAsync<VoiceMemoDto>($"/api/voice-memo/{id}"))!;
            if (memo.Status is VoiceMemoStatus.Done or VoiceMemoStatus.Failed) return memo;
            await Task.Delay(20);
        }
        throw new TimeoutException("음성 메모 처리가 끝나지 않았습니다.");
    }

    private static async Task<bool> EventuallyAsync(Func<bool> condition)
    {
        for (var i = 0; i < 250 && !condition(); i++) await Task.Delay(20);
        return condition();
    }

    [Fact]
    public async Task 업로드하면_전사와_정리를_거쳐_글이_올라간다()
    {
        using var app = new TestApp();
        app.Ai.OnChat = _ => FakeAiServer.ReplyPost();
        var client = app.CreateClient();

        var memo = await WaitAsync(client, (await UploadAsync(client)).Id);

        Assert.Equal(VoiceMemoStatus.Done, memo.Status);
        var post = await client.GetFromJsonAsync<PostDto>($"/api/posts/{memo.PostId}");
        Assert.Equal("산책한 날", post!.Title);
        Assert.Equal("첫 문단\n\n둘째 문단", post.Content);
        Assert.Equal(memo.PostId, (await client.GetFromJsonAsync<List<PostSummaryDto>>("/api/posts"))![0].Id);

        var whisper = Assert.Single(app.Ai.TranscribeRequests);
        Assert.Contains("fake-audio", whisper);
        Assert.Contains("ko", whisper);
        var llm = Assert.Single(app.Ai.ChatRequests);
        Assert.Equal("object", llm.GetProperty("format").GetProperty("type").GetString());
        Assert.Equal("오늘은 산책을 했다.", llm.GetProperty("messages")[1].GetProperty("content").GetString());
        Assert.True(await EventuallyAsync(() => Directory.GetFiles(app.MemoDirectory).Length == 0), "게시 후 녹음 원본이 남아 있다");
    }

    [Fact]
    public async Task 정리만_실패하면_재시도할_때_다시_전사하지_않는다()
    {
        using var app = new TestApp();
        app.Ai.OnChat = _ => throw new HttpRequestException("refused");
        var client = app.CreateClient();

        var failed = await WaitAsync(client, (await UploadAsync(client)).Id);
        Assert.Equal(VoiceMemoStatus.Failed, failed.Status);
        Assert.Contains("Ollama", failed.Error);
        Assert.Equal(2, (await client.GetFromJsonAsync<List<PostSummaryDto>>("/api/posts"))!.Count);

        app.Ai.OnChat = _ => FakeAiServer.ReplyPost();
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsync($"/api/voice-memo/{failed.Id}/retry", null)).StatusCode);
        var done = await WaitAsync(client, failed.Id);

        Assert.Equal(VoiceMemoStatus.Done, done.Status);
        Assert.Null(done.Error);
        Assert.Single(app.Ai.TranscribeRequests);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"/api/voice-memo/{failed.Id}/retry", null)).StatusCode);
    }

    [Theory]
    [InlineData("""{"error":"FFmpeg conversion failed."}""", HttpStatusCode.InternalServerError, "FFmpeg")]
    [InlineData("""{"text":"  \n"}""", HttpStatusCode.OK, "말소리")]
    public async Task 전사에_실패하면_녹음을_남기고_이유를_알려준다(string body, HttpStatusCode status, string expected)
    {
        using var app = new TestApp();
        app.Ai.OnTranscribe = () => FakeAiServer.Json(body, status);
        var client = app.CreateClient();

        var memo = await WaitAsync(client, (await UploadAsync(client)).Id);

        Assert.Equal(VoiceMemoStatus.Failed, memo.Status);
        Assert.Contains(expected, memo.Error);
        Assert.Single(Directory.GetFiles(app.MemoDirectory));
        Assert.Empty(app.Ai.ChatRequests);
    }

    [Theory]
    [InlineData("글로 정리했습니다!")]
    [InlineData("""{"title":"","summary":"","content":"본문"}""")]
    public async Task LLM이_형식을_어기면_글을_올리지_않는다(string reply)
    {
        using var app = new TestApp();
        app.Ai.OnChat = _ => FakeAiServer.Reply(reply);
        var client = app.CreateClient();

        Assert.Equal(VoiceMemoStatus.Failed, (await WaitAsync(client, (await UploadAsync(client)).Id)).Status);
        Assert.Equal(2, (await client.GetFromJsonAsync<List<PostSummaryDto>>("/api/posts"))!.Count);
    }

    [Fact]
    public async Task 긴_녹음은_나눠서_줄인_뒤_글로_만든다()
    {
        using var app = new TestApp { Settings = { ["VOICE_MEMO_CHUNK_CHARS"] = "500" } };
        var words = string.Join(" ", Enumerable.Range(0, 300).Select(i => $"단어{i}"));
        app.Ai.OnTranscribe = () => FakeAiServer.Json(JsonSerializer.Serialize(new { text = words }));
        app.Ai.OnChat = request => request.TryGetProperty("format", out _) ? FakeAiServer.ReplyPost() : FakeAiServer.Reply("요약");
        var client = app.CreateClient();

        Assert.Equal(VoiceMemoStatus.Done, (await WaitAsync(client, (await UploadAsync(client)).Id)).Status);

        var inputs = app.Ai.ChatRequests.Select(r => r.GetProperty("messages")[1].GetProperty("content").GetString()!).ToList();
        Assert.All(inputs, input => Assert.True(input.Length <= 500));
        Assert.Equal(words, string.Concat(inputs[..^1]));
        Assert.Equal(string.Join("\n", Enumerable.Repeat("요약", inputs.Count - 1)), inputs[^1]);
    }

    [Fact]
    public async Task 서버가_꺼져_멈춘_작업은_다시_켜면_이어서_한다()
    {
        var directory = Directory.CreateTempSubdirectory("weatherapi-tests-").FullName;
        try
        {
            using (var first = new TestApp(directory))
            {
                first.CreateClient();
                Directory.CreateDirectory(first.MemoDirectory);
                File.WriteAllText(Path.Combine(first.MemoDirectory, "a.m4a"), "audio");
                first.Sql("""
                    INSERT INTO VoiceMemos (FileName, StoredName, Status, CreatedAt)
                    VALUES ('a.m4a', 'a.m4a', 'transcribing', '2026-12-01 00:00:00');
                    """);
            }

            using var second = new TestApp(directory);
            second.Ai.OnChat = _ => FakeAiServer.ReplyPost();
            Assert.Equal(VoiceMemoStatus.Done, (await WaitAsync(second.CreateClient(), 1)).Status);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData("memo.txt", "x")]
    [InlineData("memo.m4a", "")]
    public async Task 음성이_아니거나_빈_파일은_거절한다(string fileName, string body)
    {
        using var app = new TestApp();
        var response = await app.CreateClient().PostAsync("/api/voice-memo", Audio(fileName, body));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("http://evil.example", HttpStatusCode.Forbidden)]
    [InlineData("null", HttpStatusCode.Forbidden)]
    [InlineData("http://localhost:8081", HttpStatusCode.Accepted)] // nginx 뒤에서는 포트가 다르다
    public async Task 다른_사이트에서_보낸_업로드는_막는다(string origin, HttpStatusCode expected)
    {
        using var app = new TestApp();
        app.Ai.OnChat = _ => FakeAiServer.ReplyPost();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/voice-memo") { Content = Audio() };
        request.Headers.Add("Origin", origin);
        Assert.Equal(expected, (await app.CreateClient().SendAsync(request)).StatusCode);
    }

    [Fact]
    public async Task 없는_음성_메모는_404를_준다()
    {
        using var app = new TestApp();
        var client = app.CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/voice-memo/99")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync("/api/voice-memo/99/retry", null)).StatusCode);
    }
}
