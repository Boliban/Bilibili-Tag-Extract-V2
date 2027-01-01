using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using BilibiliTagExtract.Core.Categories;
using BilibiliTagExtract.Core.Models;

namespace BilibiliTagExtract.Core.Embeddings;

/// <summary>
/// Stable text templates for embedding. Changing these rules changes the vector meaning,
/// so the template version must be bumped and old embedding cache rows become stale.
/// </summary>
public static partial class EmbeddingTextBuilder
{
    public const string TemplateVersion = "video-text.v1";
    public const string CategoryTemplateVersion = "category-text.v1";
    public const int MaxTags = 30;

    public static string BuildVideoText(VideoRecord video)
    {
        ArgumentNullException.ThrowIfNull(video);
        string title = CleanField(video.Title);
        string partition = CleanField(video.PartitionName);

        string tagText = string.Join(
            "，",
            video.Tags
                .Select(CleanTag)
                .Where(tag => tag.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(tag => tag, StringComparer.Ordinal)
                .Take(MaxTags));

        return $"标题：{(title.Length == 0 ? "-" : title)}\n" +
               $"分区：{(partition.Length == 0 ? "-" : partition)}\n" +
               $"标签：{(tagText.Length == 0 ? "-" : tagText)}";
    }

    public static string BuildCategoryText(CategoryDefinition category)
    {
        ArgumentNullException.ThrowIfNull(category);
        string name = CleanField(category.Name);
        string description = CleanField(category.Description);
        return $"类别名称：{(name.Length == 0 ? "-" : name)}\n" +
               $"类别描述：{(description.Length == 0 ? "-" : description)}";
    }

    public static string ComputeSha256(string text)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(text));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static string VideoTextHash(string text) => ComputeSha256(TemplateVersion + "\n" + text);

    public static string CleanField(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        string normalized = value.Replace("\r", " ").Replace("\n", " ").Replace("\t", " ");
        return WhitespaceRegex().Replace(normalized, " ").Trim();
    }

    private static string CleanTag(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        return CleanField(value).Replace(",", " ").Replace("，", " ");
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
