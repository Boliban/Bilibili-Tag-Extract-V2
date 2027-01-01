using System.Text;
using System.Text.Json;
using BilibiliTagExtract.Core.Embeddings;
using BilibiliTagExtract.Core.Models;

namespace BilibiliTagExtract.Core.Llm;

public sealed record LlmParseResult(bool Success, IReadOnlyDictionary<int, string> Results, string? Error);

/// <summary>
/// Versioned v3-vision prompt contract. The V3 array output format and fallback category
/// are preserved; title and cover are added while the V1 prompt stays untouched.
/// </summary>
public static class V3VisionPrompt
{
    public const string Version = "v3-vision.1";
    public const string FallbackCategoryName = "其他";
    public const int MaxTags = 30;

    public static string BuildSystemPrompt(IEnumerable<string> categoryNames, string? extraPrompt)
    {
        ArgumentNullException.ThrowIfNull(categoryNames);
        var names = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (string raw in categoryNames)
        {
            string name = (raw ?? string.Empty).Trim();
            if (name.Length > 0 && seen.Add(name))
            {
                names.Add(name);
            }
        }

        if (seen.Add(FallbackCategoryName))
        {
            names.Add(FallbackCategoryName);
        }

        var prompt = new StringBuilder();
        prompt.AppendLine("你是一个视频内容分类助手，根据标题、封面、B 站分区名和视频标签，把视频归入给定类别。");
        prompt.AppendLine($"类别（只能从中选一个）：{string.Join("、", names)}");
        prompt.AppendLine("先看分区名，再结合标题、标签和封面确认；分区与标题、标签冲突时，以更具体的标题或标签为准。");
        prompt.AppendLine("封面用于补充画面主题；封面与标题、分区、标签明显冲突时，不只看封面改判，除非标题和标签也无法提供有效信息。");
        prompt.AppendLine("忽略与内容无关的标签（广告、活动、涨粉、抽奖等）。");
        prompt.AppendLine("某些视频同时像多个类别时，选最具体、最能代表主要内容的那一个。");
        prompt.AppendLine("标题、标签和分区都完全无法判断时归入「其他」；不要仅因为封面难以辨认就归入「其他」。");
        prompt.AppendLine("必须为下面每一个序号都返回一条结果，不能漏、不能重复、不能使用列表外的类别。");
        prompt.AppendLine("只输出 JSON，不要解释、不要 markdown 代码块。");
        prompt.AppendLine("格式：{\"results\":[{\"i\":1,\"c\":\"类别\"}]}");
        if (!string.IsNullOrWhiteSpace(extraPrompt))
        {
            prompt.AppendLine();
            prompt.AppendLine("【附加要求（优先级高于上面的通用规则；只能影响判断倾向，不得改变输出格式）】");
            prompt.AppendLine(extraPrompt.Trim());
        }

        return prompt.ToString().TrimEnd();
    }

    public static string BuildItemText(int index, VideoRecord video, bool coverProvided)
    {
        ArgumentNullException.ThrowIfNull(video);
        string title = EmbeddingTextBuilder.CleanField(video.Title);
        string partition = EmbeddingTextBuilder.CleanField(video.PartitionName);
        string tags = string.Join(
            ",",
            video.Tags
                .Select(EmbeddingTextBuilder.CleanField)
                .Where(tag => tag.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(MaxTags));
        return $"{index}. 标题：{(title.Length == 0 ? "-" : title)} | 分区：{(partition.Length == 0 ? "-" : partition)} | " +
               $"标签：{(tags.Length == 0 ? "-" : tags)} | 封面：{(coverProvided ? "已提供" : "未提供")}";
    }

    public static string BuildCacheKey(
        string model,
        string promptHash,
        string canonicalItemText,
        string coverHash,
        bool coverProvided) =>
        EmbeddingTextBuilder.ComputeSha256(
            $"{Version}\n{model}\n{promptHash}\n{canonicalItemText}\n{coverHash}\n{(coverProvided ? "cover" : "no-cover")}");

    public static LlmParseResult ParseResults(string? content, int count, IReadOnlyCollection<string> categoryNames)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return new LlmParseResult(false, new Dictionary<int, string>(), "模型返回了空内容。");
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(content);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("results", out JsonElement results) ||
                results.ValueKind != JsonValueKind.Array)
            {
                return new LlmParseResult(false, new Dictionary<int, string>(), "响应缺少 results 数组。");
            }

            var allowed = new HashSet<string>(categoryNames, StringComparer.Ordinal);
            var parsed = new Dictionary<int, string>();
            foreach (JsonElement item in results.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object ||
                    !item.TryGetProperty("i", out JsonElement indexElement) ||
                    !item.TryGetProperty("c", out JsonElement categoryElement) ||
                    categoryElement.ValueKind != JsonValueKind.String)
                {
                    return new LlmParseResult(false, new Dictionary<int, string>(), "results 中存在结构不合法的条目。");
                }

                int index;
                if (indexElement.ValueKind == JsonValueKind.Number)
                {
                    if (!indexElement.TryGetInt32(out index))
                    {
                        return new LlmParseResult(false, new Dictionary<int, string>(), "序号不是整数。");
                    }
                }
                else if (indexElement.ValueKind == JsonValueKind.String &&
                         int.TryParse(indexElement.GetString(), out index))
                {
                }
                else
                {
                    return new LlmParseResult(false, new Dictionary<int, string>(), "序号不是整数。");
                }

                if (index < 1 || index > count)
                {
                    return new LlmParseResult(false, new Dictionary<int, string>(), $"序号 {index} 超出 1..{count}。");
                }

                if (parsed.ContainsKey(index))
                {
                    return new LlmParseResult(false, new Dictionary<int, string>(), $"序号 {index} 重复。");
                }

                string category = (categoryElement.GetString() ?? string.Empty).Trim();
                if (!allowed.Contains(category))
                {
                    return new LlmParseResult(false, new Dictionary<int, string>(), $"类别“{category}”不在类别列表中。");
                }

                parsed[index] = category;
            }

            if (parsed.Count != count)
            {
                IEnumerable<int> missing = Enumerable.Range(1, count).Where(index => !parsed.ContainsKey(index));
                return new LlmParseResult(false, new Dictionary<int, string>(), $"响应缺少序号：{string.Join(",", missing)}。");
            }

            return new LlmParseResult(true, parsed, null);
        }
        catch (JsonException exception)
        {
            return new LlmParseResult(false, new Dictionary<int, string>(), "响应不是合法 JSON：" + exception.Message);
        }
    }
}
