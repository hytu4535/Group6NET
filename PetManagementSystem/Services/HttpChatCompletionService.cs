using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace PetManagementSystem.Services;

public class HttpChatCompletionService(
    HttpClient httpClient,
    IConfiguration configuration,
    ILogger<HttpChatCompletionService> logger) : IChatCompletionService
{
    public async Task<string> CompleteAsync(
        string systemPrompt,
        string context,
        IReadOnlyList<(string Role, string Content)> history,
        string question,
        CancellationToken cancellationToken = default)
    {
        var baseUrl = configuration["AIChat:BaseUrl"];
        var model = configuration["AIChat:Model"];
        var apiKey = configuration["AIChat:ApiKey"];

        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            throw new InvalidOperationException("AIChat:BaseUrl chưa được cấu hình.");
        }

        var messages = new List<ChatMessage>
        {
            new("system", systemPrompt),
            new("system", $"Dữ liệu được backend truy vấn và giới hạn theo tài khoản hiện tại:\n{context}")
        };

        foreach (var item in history.TakeLast(10))
        {
            messages.Add(new ChatMessage(item.Role, item.Content));
        }

        messages.Add(new ChatMessage("user", question));

        var endpoint = new Uri(new Uri(EnsureTrailingSlash(baseUrl)), "chat/completions");
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        request.Content = JsonContent.Create(
            new ChatCompletionRequest
            {
                Model = string.IsNullOrWhiteSpace(model) ? "gpt-4o-mini" : model,
                Messages = messages,
                Temperature = 0.2
            });

        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            request.Headers.Authorization =
                new AuthenticationHeaderValue("Bearer", apiKey);
        }

        using var response = await httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            logger.LogWarning("AI chat API returned HTTP {StatusCode}", (int)response.StatusCode);
            throw new HttpRequestException(
                $"AI chat API returned HTTP {(int)response.StatusCode}.",
                null,
                response.StatusCode);
        }

        var result = await response.Content.ReadFromJsonAsync<ChatCompletionResponse>(
            cancellationToken: cancellationToken);
        var reply = result?.Choices?.FirstOrDefault()?.Message?.Content?.Trim();

        if (string.IsNullOrWhiteSpace(reply))
        {
            throw new InvalidOperationException("AI chat API returned an empty response.");
        }

        return reply;
    }

    private static string EnsureTrailingSlash(string baseUrl) =>
        baseUrl.EndsWith('/') ? baseUrl : $"{baseUrl}/";

    private sealed class ChatCompletionRequest
    {
        [JsonPropertyName("model")]
        public string Model { get; init; } = string.Empty;

        [JsonPropertyName("messages")]
        public List<ChatMessage> Messages { get; init; } = [];

        [JsonPropertyName("temperature")]
        public double Temperature { get; init; }
    }

    private sealed record ChatMessage(
        [property: JsonPropertyName("role")] string Role,
        [property: JsonPropertyName("content")] string Content);

    private sealed class ChatCompletionResponse
    {
        [JsonPropertyName("choices")]
        public List<ChatChoice>? Choices { get; set; }
    }

    private sealed class ChatChoice
    {
        [JsonPropertyName("message")]
        public ChatMessageResponse? Message { get; set; }
    }

    private sealed class ChatMessageResponse
    {
        [JsonPropertyName("content")]
        public string? Content { get; set; }
    }
}
