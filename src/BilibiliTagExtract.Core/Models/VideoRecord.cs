namespace BilibiliTagExtract.Core.Models;

public sealed record VideoRecord(
    long Id,
    string Bvid,
    string Title,
    string PartitionName,
    string? CoverUrl,
    IReadOnlyList<string> Tags,
    long ViewAt,
    string? AuthorName);
