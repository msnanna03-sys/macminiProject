using System.Text.Json;

namespace WeatherApi;

public record ChatRequest(List<ChatMessage>? Messages);

public static class ChatEndpoints
{
    private const int MaxHistory = 20;
    private const int MaxMessageLength = 8000;

    private const string SystemPrompt =
        "당신은 맥미니 홈서버에서 동작하는 개인 비서입니다. 한국어로 간결하고 정확하게 답하세요. " +
        "모르는 것은 모른다고 말하세요. 날씨, 실내 온도, 뉴스 같은 실시간 데이터에는 접근할 수 없습니다.";

    public static void MapChat(this IEndpointRouteBuilder app) =>
        app.MapPost("/api/chat", ChatAsync)
            .WithName("Chat")
            .WithTags("Chat")
            .Produces(StatusCodes.Status200OK, contentType: "application/x-ndjson")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status502BadGateway);

    /// <summary>
    /// 응답은 한 줄에 JSON 하나(NDJSON): {"content":"..."} 여러 줄 뒤에 {"done":true}.
    /// 답변 도중 실패하면 마지막 줄이 {"error":"..."}이고, 시작 전에 실패하면 502를 돌려준다.
    /// </summary>
    private static async Task<IResult> ChatAsync(
        ChatRequest request, ILlmClient llm, HttpContext context, CancellationToken ct)
    {
        if (request.Messages is not { Count: > 0 } history
            || history[^1].Role != "user"
            || history.Any(m => m.Role is not ("user" or "assistant") || string.IsNullOrWhiteSpace(m.Content)))
            return Results.Problem("messages는 user/assistant 메시지 목록이고 user 메시지로 끝나야 합니다.",
                statusCode: StatusCodes.Status400BadRequest);
        if (history[^1].Content.Length > MaxMessageLength)
            return Results.Problem($"메시지는 {MaxMessageLength}자 이하여야 합니다.",
                statusCode: StatusCodes.Status400BadRequest);

        List<ChatMessage> messages = [new("system", SystemPrompt), .. history.TakeLast(MaxHistory)];
        await using var tokens = llm.StreamAsync(messages, ct).GetAsyncEnumerator(ct);

        bool hasNext;
        try
        {
            // 첫 조각을 받은 뒤에 응답을 시작해야 연결 실패를 HTTP 상태 코드로 알릴 수 있다.
            hasNext = await tokens.MoveNextAsync();
        }
        catch (LocalAiException e)
        {
            return Results.Problem(e.Message, statusCode: StatusCodes.Status502BadGateway);
        }

        context.Response.ContentType = "application/x-ndjson; charset=utf-8";
        context.Response.Headers.CacheControl = "no-cache";
        try
        {
            while (hasNext)
            {
                await WriteLineAsync(context.Response, new { content = tokens.Current }, ct);
                hasNext = await tokens.MoveNextAsync();
            }
            await WriteLineAsync(context.Response, new { done = true }, ct);
        }
        catch (LocalAiException e)
        {
            await WriteLineAsync(context.Response, new { error = e.Message }, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // 사용자가 중지했거나 화면을 떠났다. Ollama 요청도 함께 취소된다.
        }
        return Results.Empty;
    }

    private static async Task WriteLineAsync(HttpResponse response, object line, CancellationToken ct)
    {
        await response.WriteAsync(JsonSerializer.Serialize(line, JsonSerializerOptions.Web) + "\n", ct);
        await response.Body.FlushAsync(ct);
    }
}
