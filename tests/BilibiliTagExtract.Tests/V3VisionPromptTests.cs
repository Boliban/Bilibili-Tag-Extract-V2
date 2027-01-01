using System.Text.Json;
using BilibiliTagExtract.Core.Llm;

namespace BilibiliTagExtract.Tests;

public sealed class V3VisionPromptTests
{
    [Fact]
    public void System_prompt_keeps_v3_array_format_and_adds_other_once()
    {
        string prompt = V3VisionPrompt.BuildSystemPrompt(["科技", "猫咪", "其他"], "优先具体类别");

        Assert.Contains("类别（只能从中选一个）：科技、猫咪、其他", prompt);
        Assert.Equal(1, prompt.Split("类别（只能从中选一个）：科技、猫咪、其他", StringSplitOptions.None).Length - 1);
        Assert.Contains("{\"results\":[{\"i\":1,\"c\":\"类别\"}]}", prompt);
        Assert.Contains("封面", prompt);
        Assert.Contains("附加要求", prompt);
        Assert.Contains("优先具体类别", prompt);
    }

    [Fact]
    public void Parser_accepts_complete_mapping_and_numeric_string_indices()
    {
        LlmParseResult result = V3VisionPrompt.ParseResults(
            "{\"results\":[{\"i\":\"1\",\"c\":\"科技\"},{\"i\":2,\"c\":\"其他\"}]}",
            2,
            ["科技", "其他"]);

        Assert.True(result.Success, result.Error);
        Assert.Equal("科技", result.Results[1]);
        Assert.Equal("其他", result.Results[2]);
    }

    [Theory]
    [InlineData("", "空内容")]
    [InlineData("not json", "合法 JSON")]
    [InlineData("{\"results\":[{\"i\":1,\"c\":\"科技\"}]}", "缺少序号")]
    [InlineData("{\"results\":[{\"i\":1,\"c\":\"科技\"},{\"i\":1,\"c\":\"其他\"}]}", "重复")]
    [InlineData("{\"results\":[{\"i\":1,\"c\":\"科技类\"},{\"i\":2,\"c\":\"其他\"}]}", "不在类别列表")]
    public void Parser_rejects_incomplete_or_invalid_results(string content, string expectedError)
    {
        LlmParseResult result = V3VisionPrompt.ParseResults(content, 2, ["科技", "其他"]);

        Assert.False(result.Success);
        Assert.Contains(expectedError, result.Error);
    }

    [Fact]
    public void Cache_key_changes_when_cover_or_prompt_changes()
    {
        string first = V3VisionPrompt.BuildCacheKey("model", "prompt", "item", "cover", true);
        string same = V3VisionPrompt.BuildCacheKey("model", "prompt", "item", "cover", true);
        string noCover = V3VisionPrompt.BuildCacheKey("model", "prompt", "item", "none", false);

        Assert.Equal(first, same);
        Assert.NotEqual(first, noCover);
        Assert.Equal(64, first.Length);
    }
}
