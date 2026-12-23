using System.Net;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace WeatherApi.Tests;

/// <summary>Ollama와 whisper-server 자리에 들어가는 가짜 서버. 실제 클라이언트 코드가 만든 HTTP 요청을 받는다.</summary>
public class FakeAiServer : HttpMessageHandler
{
    public List<JsonElement> ChatRequests { get; } = [];
    public List<string> TranscribeRequests { get; } = [];

    public Func<JsonElement, HttpResponseMessage> OnChat { get; set; } = _ => Reply("안녕", "하세요");
    public Func<HttpResponseMessage> OnTranscribe { get; set; } = () => Json("""{"text":" 오늘은 산책을 했다. \n"}""");

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        switch (request.RequestUri!.AbsoluteUri)
        {
            case "http://ollama.test/api/chat":
                var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct)).RootElement;
                lock (ChatRequests) ChatRequests.Add(body);
                return OnChat(body);
            case "http://whisper.test/inference":
                var form = await request.Content!.ReadAsStringAsync(ct);
                lock (TranscribeRequests) TranscribeRequests.Add(form);
                return OnTranscribe();
            default:
                throw new InvalidOperationException($"예상하지 못한 요청: {request.RequestUri}");
        }
    }

    public static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    public static string Chunk(string content) =>
        JsonSerializer.Serialize(new { model = "m", message = new { role = "assistant", content }, done = false }) + "\n";

    public const string DoneLine = """{"model":"m","message":{"role":"assistant","content":""},"done":true,"done_reason":"stop"}""" + "\n";

    public static HttpResponseMessage Reply(params string[] parts) =>
        Json(string.Concat(parts.Select(Chunk)) + DoneLine);

    public static HttpResponseMessage ReplyPost(string title = "산책한 날", string content = "첫 문단\n\n둘째 문단") =>
        Reply(JsonSerializer.Serialize(new { title, summary = "산책했다.", content }));
}

/// <summary>테스트마다 새 임시 폴더와 DB를 쓰는 앱. 외부로 나가는 수집 워커는 뺀다.</summary>
public class TestApp : WebApplicationFactory<Program>
{
    private readonly bool _ownsDirectory;

    public TestApp(string? directory = null)
    {
        _ownsDirectory = directory is null;
        DataDirectory = directory ?? Directory.CreateTempSubdirectory("weatherapi-tests-").FullName;
    }

    public string DataDirectory { get; }
    public string DbPath => Path.Combine(DataDirectory, "test.db");
    public string MemoDirectory => Path.Combine(DataDirectory, "voice-memos");
    public FakeAiServer Ai { get; } = new();
    public Dictionary<string, string> Settings { get; } = [];

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:History", $"Data Source={DbPath};Pooling=False");
        builder.UseSetting("VOICE_MEMO_DIR", MemoDirectory);
        builder.UseSetting("OLLAMA_BASE_URL", "http://ollama.test");
        builder.UseSetting("OLLAMA_MODEL", "test-model");
        builder.UseSetting("WHISPER_BASE_URL", "http://whisper.test/");
        foreach (var (key, value) in Settings) builder.UseSetting(key, value);

        builder.ConfigureServices(services =>
        {
            foreach (var worker in services.Where(s => s.ServiceType == typeof(IHostedService)
                && (s.ImplementationType == typeof(CollectorWorker) || s.ImplementationType == typeof(NewsCollectorWorker))).ToList())
                services.Remove(worker);
            services.AddHttpClient<ILlmClient, OllamaClient>().ConfigurePrimaryHttpMessageHandler(() => Ai);
            services.AddHttpClient<ITranscriber, WhisperClient>().ConfigurePrimaryHttpMessageHandler(() => Ai);
        });
    }

    public void Sql(string sql)
    {
        using var connection = new SqliteConnection($"Data Source={DbPath};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && _ownsDirectory && Directory.Exists(DataDirectory)) Directory.Delete(DataDirectory, recursive: true);
    }
}

/// <summary>테스트가 한 조각씩 밀어 넣는 응답 본문. 스트리밍이 실제로 즉시 전달되는지 확인할 때 쓴다.</summary>
public class PushStream : Stream
{
    private readonly Channel<byte[]> _chunks = Channel.CreateUnbounded<byte[]>();

    public void Push(string text) => _chunks.Writer.TryWrite(Encoding.UTF8.GetBytes(text));
    public void Complete() => _chunks.Writer.Complete();

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
    {
        if (!await _chunks.Reader.WaitToReadAsync(ct)) return 0;
        var chunk = await _chunks.Reader.ReadAsync(ct);
        chunk.CopyTo(buffer);
        return chunk.Length;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct) =>
        ReadAsync(buffer.AsMemory(offset, count), ct).AsTask();
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
