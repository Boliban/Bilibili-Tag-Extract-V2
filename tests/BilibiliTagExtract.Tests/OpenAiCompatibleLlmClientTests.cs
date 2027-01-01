using System.Net;
using System.Text;
using BilibiliTagExtract.Infrastructure.Llm;

namespace BilibiliTagExtract.Tests;

public sealed class OpenAiCompatibleLlmClientTests
{
    [Fact]
    public async Task Sends_v3_vision_content_blocks_and_parses_assistant_content()
    {
        var handler = new CapturingHandler();
        using var httpClient = new HttpClient(handler);
        var client = new OpenAiCompatibleLlmClient(httpClient);
        var request = new LlmRequest(
            "https://llm.example/v1",
            "fake-vision",
            "test-secret",
            V3VisionPromptForTest(),
            [
                LlmUserPart.TextPart("1. 标题：测试 | 分区：科技 | 标签：编程 | 封面：已提供"),
                LlmUserPart.ImagePart("data:image/jpeg;base64,AQID"),
            ]);

        string content = await client.CompleteAsync(request, TestContext.Current.CancellationToken);

        Assert.Contains("results", content);
        Assert.Equal("https://llm.example/v1/chat/completions", handler.RequestUri?.ToString());
        Assert.Equal("Bearer test-secret", handler.Authorization);
        Assert.NotNull(handler.Body);
        Assert.Contains("\"model\":\"fake-vision\"", handler.Body);
        Assert.Contains("\"type\":\"image_url\"", handler.Body);
        Assert.Contains("data:image/jpeg;base64,AQID", handler.Body);
        Assert.Contains("\"response_format\":{\"type\":\"json_object\"}", handler.Body);
        Assert.Contains("\"role\":\"system\"", handler.Body);
    }

    [Fact]
    public async Task Reports_empty_content_without_pretending_it_is_a_label()
    {
        using var httpClient = new HttpClient(new StaticHandler(
            "{\"choices\":[{\"message\":{\"content\":\"   \"},\"finish_reason\":\"stop\"}]}"));
        var client = new OpenAiCompatibleLlmClient(httpClient);
        var request = new LlmRequest(
            "https://llm.example",
            "fake",
            "test-key",
            V3VisionPromptForTest(),
            [LlmUserPart.TextPart("1. 标题：测试")]);

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => client.CompleteAsync(request, TestContext.Current.CancellationToken));
        Assert.Contains("空内容", error.Message);
        Assert.Contains("finish_reason=stop", error.Message);
    }

    private static string V3VisionPromptForTest() =>
        BilibiliTagExtract.Core.Llm.V3VisionPrompt.BuildSystemPrompt(["科技", "其他"], null);

    private sealed class CapturingHandler : HttpMessageHandler
    {
        public string? RequestUri { get; private set; }

        public string? Authorization { get; private set; }

        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestUri = request.RequestUri?.ToString();
            Authorization = request.Headers.Authorization?.ToString();
            Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "{\"choices\":[{\"message\":{\"content\":\"{\\\"results\\\":[{\\\"i\\\":1,\\\"c\\\":\\\"科技\\\"}]}\"},\"finish_reason\":\"stop\"}]}",
                    Encoding.UTF8,
                    "application/json"),
            };
        }
    }

    private sealed class StaticHandler(string response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(response, Encoding.UTF8, "application/json"),
            });
    }
}
