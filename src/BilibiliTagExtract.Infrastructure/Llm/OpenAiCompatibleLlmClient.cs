using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace BilibiliTagExtract.Infrastructure.Llm;

public sealed class OpenAiCompatibleLlmClient(HttpClient httpClient) : ILlmClient
{
    public async Task<string> CompleteAsync(LlmRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.ApiKey))
        {
            throw new InvalidOperationException("缺少 LLM API Key。请设置 DEEPSEEK_API_KEY，或在设置页填写仅本次运行有效的会话密钥。");
        }

        if (!Uri.TryCreate(request.BaseUrl.Trim(), UriKind.Absolute, out Uri? baseUri) ||
            (baseUri.Scheme != Uri.UriSchemeHttps && baseUri.Scheme != Uri.UriSchemeHttp) ||
            (baseUri.Scheme == Uri.UriSchemeHttp && !baseUri.IsLoopback))
        {
            throw new InvalidOperationException("LLM Base URL 必须是 HTTPS；HTTP 仅允许 localhost/回环地址。");
        }

        string root = request.BaseUrl.Trim().TrimEnd('/');
        string endpoint = root.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)
            ? root
            : root + "/chat/completions";
        string systemPrompt = request.SystemPrompt;
        if (!systemPrompt.Contains("json", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("系统提示词必须包含 json 字样，以满足 JSON Output 的接口要求。");
        }

        object[] content = request.UserParts
            .Select(part => part.IsImage
                ? (object)new
                {
                    type = "image_url",
                    image_url = new { url = part.ImageDataUrl ?? string.Empty, detail = "low" },
                }
                : new { type = "text", text = part.Text })
            .ToArray();
        var body = new
        {
            model = request.Model,
            messages = new object[]
            {
                new { role = "system", content = systemPrompt },
                new { role = "user", content },
            },
            temperature = 0.1,
            max_tokens = 8192,
            response_format = new { type = "json_object" },
            stream = false,
        };

        using var message = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"),
        };
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", request.ApiKey);
        using HttpResponseMessage response = await httpClient.SendAsync(
            message,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false);
        string responseText = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"LLM 请求失败（HTTP {(int)response.StatusCode}）：{Truncate(responseText, 300)}");
        }

        using JsonDocument document = JsonDocument.Parse(responseText);
        if (!document.RootElement.TryGetProperty("choices", out JsonElement choices) ||
            choices.ValueKind != JsonValueKind.Array ||
            choices.GetArrayLength() == 0)
        {
            throw new InvalidOperationException("LLM 响应缺少 choices。");
        }

        JsonElement first = choices[0];
        string? finishReason = first.TryGetProperty("finish_reason", out JsonElement finish) && finish.ValueKind == JsonValueKind.String
            ? finish.GetString()
            : null;
        if (!first.TryGetProperty("message", out JsonElement assistant) ||
            !assistant.TryGetProperty("content", out JsonElement contentElement) ||
            contentElement.ValueKind != JsonValueKind.String)
        {
            throw new InvalidOperationException("LLM 响应缺少 message.content。");
        }

        string contentText = contentElement.GetString() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(contentText))
        {
            throw new InvalidOperationException(
                $"LLM 返回了空内容（finish_reason={finishReason ?? "unknown"}）。");
        }

        return contentText;
    }

    private static string Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        string singleLine = value.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return singleLine.Length <= maxLength ? singleLine : singleLine[..maxLength] + "…";
    }
}
