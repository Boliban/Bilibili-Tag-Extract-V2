using System.Globalization;
using System.Text.Json;
using BilibiliTagExtract.Core.Models;

namespace BilibiliTagExtract.Infrastructure.Import;

public sealed record V1ImportResult(
    IReadOnlyList<VideoRecord> Videos,
    int SourceRecords,
    int SkippedRecords);

/// <summary>
/// Reads the V1 merged history JSON without referencing the V1 project or its credentials.
/// Only archive records with a non-empty BV id are retained.
/// </summary>
public static class V1HistoryImporter
{
    public static V1ImportResult ParseFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            throw new FileNotFoundException("找不到要导入的 JSON 文件。", path);
        }

        using FileStream stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using JsonDocument document = JsonDocument.Parse(stream, new JsonDocumentOptions
        {
            AllowTrailingCommas = true,
            CommentHandling = JsonCommentHandling.Skip,
        });
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("V1 合并文件应以 JSON 数组为顶层。");
        }

        int sourceRecords = 0;
        int skipped = 0;
        var byBvid = new Dictionary<string, VideoRecord>(StringComparer.Ordinal);
        var order = new List<string>();
        foreach (JsonElement item in document.RootElement.EnumerateArray())
        {
            sourceRecords++;
            if (item.ValueKind != JsonValueKind.Object)
            {
                skipped++;
                continue;
            }

            string? business = GetString(item, "business");
            if (!string.Equals(business, "archive", StringComparison.OrdinalIgnoreCase))
            {
                skipped++;
                continue;
            }

            string bvid = (GetString(item, "bvid") ?? string.Empty).Trim();
            if (bvid.Length == 0)
            {
                skipped++;
                continue;
            }

            VideoRecord record = new(
                0,
                bvid,
                GetString(item, "title") ?? string.Empty,
                GetString(item, "tag_name") ?? string.Empty,
                NullIfBlank(GetString(item, "cover")),
                ReadTags(item),
                GetInt64(item, "view_at"),
                NullIfBlank(GetString(item, "author_name")));

            if (!byBvid.ContainsKey(bvid))
            {
                order.Add(bvid);
            }

            byBvid[bvid] = record;
        }

        return new V1ImportResult(order.Select(bvid => byBvid[bvid]).ToArray(), sourceRecords, skipped);
    }

    private static IReadOnlyList<string> ReadTags(JsonElement item)
    {
        if (!item.TryGetProperty("detail_tags", out JsonElement tags) || tags.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var result = new List<string>();
        foreach (JsonElement tag in tags.EnumerateArray())
        {
            string? value = tag.ValueKind switch
            {
                JsonValueKind.String => tag.GetString(),
                JsonValueKind.Object => GetString(tag, "tag_name"),
                _ => null,
            };
            if (!string.IsNullOrWhiteSpace(value))
            {
                result.Add(value.Trim());
            }
        }

        return result;
    }

    private static string? GetString(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out JsonElement value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null,
        };
    }

    private static long GetInt64(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out JsonElement value))
        {
            return 0;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long number))
        {
            return number;
        }

        if (value.ValueKind == JsonValueKind.String &&
            long.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed))
        {
            return parsed;
        }

        return 0;
    }

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
