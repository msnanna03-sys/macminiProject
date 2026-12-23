using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WeatherApi;

public record ChatMessage(string Role, string Content);

/// <summary>로컬 AI 서버(Ollama, whisper-server) 호출이 실패했을 때. Message는 화면에 그대로 보여 줄 수 있다.</summary>
public class LocalAiException(string message, Exception? inner = null) : Exception(message, inner);

public interface ILlmClient
{
    /// <summary>답변을 생성되는 대로 조각조각 돌려준다.</summary>
    IAsyncEnumerable<string> StreamAsync(IReadOnlyList<ChatMessage> messages, CancellationToken ct);

    /// <summary>답변 전체를 한 번에 돌려준다. schema를 주면 그 JSON 스키마에 맞춘 답변을 요청한다.</summary>
    Task<string> CompleteAsync(IReadOnlyList<ChatMessage> messages, object? schema, CancellationToken ct);
}

/// <summary>
/// Ollama REST API 클라이언트. macOS의 Docker에서는 GPU를 쓸 수 없으므로 Ollama는 macOS에 직접 설치하고
/// OLLAMA_BASE_URL로 주소를 지정한다. (컨테이너에서는 http://host.docker.internal:11434)
/// </summary>
public class OllamaClient(HttpClient http, IConfiguration config) : ILlmClient
{
    public const string DefaultBaseUrl = "http://localhost:11434";
    private const string DefaultModel = "gemma4:26b";

    private readonly string _model = config.GetText("OLLAMA_MODEL", DefaultModel);

    public async IAsyncEnumerable<string> StreamAsync(
        IReadOnlyList<ChatMessage> messages, [EnumeratorCancellation] CancellationToken ct)
    {
        using var response = await SendAsync(messages, schema: null, ct);
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(stream);

        while (await ReadLineAsync(reader, ct) is { } line)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var chunk = ParseChunk(line);
            if (chunk.Error is { } error)
                throw new LocalAiException($"Ollama 오류: {error}");
            if (chunk.Message?.Content is { Length: > 0 } content)
                yield return content;
            if (chunk.Done)
                yield break;
        }

        // Ollama는 done: true 없이 끝난 스트림을 미완성으로 정의한다.
        throw new LocalAiException("Ollama 응답이 중간에 끊겼습니다.");
    }

    public async Task<string> CompleteAsync(
        IReadOnlyList<ChatMessage> messages, object? schema, CancellationToken ct)
    {
        // 긴 생성에도 HTTP 타임아웃에 걸리지 않도록 내부적으로는 항상 스트리밍으로 받는다.
        using var response = await SendAsync(messages, schema, ct);
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(stream);
        var text = new System.Text.StringBuilder();

        while (await ReadLineAsync(reader, ct) is { } line)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var chunk = ParseChunk(line);
            if (chunk.Error is { } error)
                throw new LocalAiException($"Ollama 오류: {error}");
            text.Append(chunk.Message?.Content);
            if (!chunk.Done) continue;
            if (chunk.DoneReason == "length")
                throw new LocalAiException("Ollama 답변이 길이 제한에 걸려 잘렸습니다. OLLAMA_NUM_CTX를 늘려 주세요.");
            return text.ToString();
        }

        throw new LocalAiException("Ollama 응답이 중간에 끊겼습니다.");
    }

    private async Task<HttpResponseMessage> SendAsync(
        IReadOnlyList<ChatMessage> messages, object? schema, CancellationToken ct)
    {
        var body = new OllamaRequest(
            _model,
            messages,
            Stream: true,
            Think: config.GetValue("OLLAMA_THINK", false),
            // 음수면 모델을 메모리에 계속 둔다. 숫자 문자열은 Ollama가 거절하므로 단위(m, h)를 붙인다.
            KeepAlive: config.GetText("OLLAMA_KEEP_ALIVE", "-1m"),
            // Ollama 기본 컨텍스트(4096)를 넘는 입력은 경고 없이 앞부분이 잘리므로 명시한다.
            Options: new OllamaOptions(config.GetValue("OLLAMA_NUM_CTX", 16384)),
            Format: schema);

        using var request = new HttpRequestMessage(HttpMethod.Post, "api/chat") { Content = JsonContent.Create(body) };
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new LocalAiException($"Ollama({http.BaseAddress})에 연결하지 못했습니다. 실행 중인지 확인해 주세요.", e);
        }

        if (response.IsSuccessStatusCode) return response;

        using (response)
        {
            var detail = await response.Content.ReadAsStringAsync(ct);
            throw new LocalAiException(response.StatusCode == System.Net.HttpStatusCode.NotFound
                ? $"Ollama에 '{_model}' 모델이 없습니다. `ollama pull {_model}`을 먼저 실행해 주세요."
                : $"Ollama 오류({(int)response.StatusCode}): {detail}");
        }
    }

    private static async Task<string?> ReadLineAsync(StreamReader reader, CancellationToken ct)
    {
        try
        {
            return await reader.ReadLineAsync(ct);
        }
        catch (Exception e) when (e is IOException or HttpRequestException)
        {
            throw new LocalAiException("Ollama 응답이 중간에 끊겼습니다.", e);
        }
    }

    private static OllamaChunk ParseChunk(string line)
    {
        try
        {
            return JsonSerializer.Deserialize<OllamaChunk>(line, JsonSerializerOptions.Web)!;
        }
        catch (JsonException e)
        {
            throw new LocalAiException("Ollama 응답을 해석하지 못했습니다.", e);
        }
    }

    private record OllamaRequest(
        string Model,
        IReadOnlyList<ChatMessage> Messages,
        bool Stream,
        bool Think,
        [property: JsonPropertyName("keep_alive")] string KeepAlive,
        OllamaOptions Options,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] object? Format);

    private record OllamaOptions([property: JsonPropertyName("num_ctx")] int NumCtx);

    private record OllamaChunk(
        ChatMessage? Message,
        bool Done,
        [property: JsonPropertyName("done_reason")] string? DoneReason,
        string? Error);
}

public static class ConfigurationExtensions
{
    /// <summary>compose가 빈 문자열로 넘긴 환경변수도 "설정 안 함"으로 본다.</summary>
    public static string GetText(this IConfiguration config, string key, string fallback) =>
        config[key] is { } value && !string.IsNullOrWhiteSpace(value) ? value : fallback;
}
