using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace AdaTrace.Summaries;

/// <summary>What a model returns for one unit.</summary>
public sealed record ModelReply(string Summary, long InputTokens, long OutputTokens);

/// <summary>A language model that writes one summary per call. Tests use a fake; nothing in CI calls a real one.</summary>
public interface ISummaryModel
{
    string Name { get; }
    Task<ModelReply> SummarizeAsync(string prompt, CancellationToken cancellation);
}

/// <summary>
/// OpenAI Chat Completions with strict structured output (the reply is {"summary": "..."}) and low reasoning
/// effort. Plain HTTP, no SDK dependency. Rate limits and server errors are retried with backoff.
/// </summary>
public sealed class OpenAiSummaryModel(string model, string apiKey, HttpClient? http = null) : ISummaryModel, IDisposable
{
    private const int MaxAttempts = 6;
    private readonly HttpClient http = http ?? new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
    private readonly string requestJson = JsonSerializer.Serialize(new
    {
        model,
        response_format = new { type = "json_schema", json_schema = new { name = "summary", strict = true, schema = SummaryPrompt.ReplySchema } },
        reasoning_effort = "low",
        max_completion_tokens = 4000,
    });

    public string Name => model;

    public async Task<ModelReply> SummarizeAsync(string prompt, CancellationToken cancellation)
    {
        // Request body: the fixed settings plus this unit's messages.
        var body = JsonSerializer.Deserialize<Dictionary<string, object>>(requestJson)!;
        body["messages"] = new object[] { new { role = "system", content = SummaryPrompt.System }, new { role = "user", content = prompt } };
        var payload = JsonSerializer.Serialize(body);

        for (var attempt = 1; ; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.openai.com/v1/chat/completions")
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json"),
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            HttpResponseMessage? response = null;
            try
            {
                response = await http.SendAsync(request, cancellation);
                var json = await response.Content.ReadAsStringAsync(cancellation);
                if (response.IsSuccessStatusCode) return Parse(json);
                if (!Retryable(response.StatusCode) || attempt == MaxAttempts)
                    throw new HttpRequestException(
                        $"OpenAI returned {(int)response.StatusCode}: {json[..Math.Min(400, json.Length)]}", null, response.StatusCode);
            }
            catch (Exception e) when (e is HttpRequestException { StatusCode: null } or TaskCanceledException && !cancellation.IsCancellationRequested
                                      && attempt < MaxAttempts)
            {
                // Network failure or timeout: retry below.
            }
            var wait = response?.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(Math.Pow(2, attempt));
            response?.Dispose();
            await Task.Delay(wait, cancellation);
        }
    }

    private static bool Retryable(HttpStatusCode status) => status is HttpStatusCode.TooManyRequests or >= HttpStatusCode.InternalServerError;

    private static ModelReply Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var usage = doc.RootElement.GetProperty("usage");
        var message = doc.RootElement.GetProperty("choices")[0].GetProperty("message");
        if (message.TryGetProperty("refusal", out var refusal) && refusal.ValueKind == JsonValueKind.String)
            throw new InvalidOperationException($"model refused: {refusal.GetString()}");
        var content = message.GetProperty("content").GetString() ?? throw new InvalidDataException("empty reply");
        using var reply = JsonDocument.Parse(content);
        var summary = reply.RootElement.GetProperty("summary").GetString()?.Trim();
        if (string.IsNullOrEmpty(summary)) throw new InvalidDataException("empty summary");
        return new ModelReply(summary, usage.GetProperty("prompt_tokens").GetInt64(), usage.GetProperty("completion_tokens").GetInt64());
    }

    public void Dispose() => http.Dispose();
}
