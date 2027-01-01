namespace BilibiliTagExtract.Core.Models;

public sealed record DistributionItem(string Name, int Count, double Share);

public sealed record LibraryStats(
    int VideoCount,
    int EmbeddedCount,
    int LabeledCount,
    int CategoryCount,
    double AverageScore,
    IReadOnlyList<DistributionItem> Categories,
    IReadOnlyList<DistributionItem> Origins,
    IReadOnlyList<DistributionItem> Months);
