using System.Collections.ObjectModel;
using BilibiliTagExtract.App.Services;
using BilibiliTagExtract.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BilibiliTagExtract.App.ViewModels;

public sealed partial class AnalyticsViewModel(AppServices services) : PageViewModel
{
    public override string Eyebrow => "ANALYTICS";

    public override string Title => "分析";

    public override string Description => "类别、来源与时间分布直接从本地 SQLite 聚合，不触发模型调用。";

    [ObservableProperty]
    public partial int VideoCount { get; set; }

    [ObservableProperty]
    public partial int LabeledCount { get; set; }

    [ObservableProperty]
    public partial int EmbeddedCount { get; set; }

    [ObservableProperty]
    public partial int UnlabeledCount { get; set; }

    [ObservableProperty]
    public partial string CoverageText { get; set; } = "0%";

    [ObservableProperty]
    public partial string VectorCoverageText { get; set; } = "0%";

    [ObservableProperty]
    public partial string AverageScoreText { get; set; } = "—";

    public ObservableCollection<DistributionBarItem> CategoryBars { get; } = [];

    public ObservableCollection<DistributionBarItem> OriginBars { get; } = [];

    public ObservableCollection<DistributionBarItem> MonthBars { get; } = [];

    public VectorMapViewModel Map { get; } = new(services);

    public override async Task RefreshAsync()
    {
        LibraryStats stats = services.Store.GetStats(services.GetActiveEmbeddingModelId());
        VideoCount = stats.VideoCount;
        LabeledCount = stats.LabeledCount;
        EmbeddedCount = stats.EmbeddedCount;
        UnlabeledCount = Math.Max(0, stats.VideoCount - stats.LabeledCount);
        CoverageText = stats.VideoCount == 0 ? "0%" : ((double)stats.LabeledCount / stats.VideoCount).ToString("P0");
        VectorCoverageText = stats.VideoCount == 0 ? "0%" : ((double)stats.EmbeddedCount / stats.VideoCount).ToString("P0");
        AverageScoreText = stats.LabeledCount == 0 ? "—" : stats.AverageScore.ToString("0.000");
        Replace(CategoryBars, stats.Categories);
        Replace(OriginBars, stats.Origins);
        Replace(MonthBars, stats.Months);
        await Map.RefreshAsync();
    }

    private static void Replace(ObservableCollection<DistributionBarItem> target, IReadOnlyList<DistributionItem> source)
    {
        target.Clear();
        foreach (DistributionItem item in source)
        {
            target.Add(DistributionBarItem.From(item));
        }
    }
}

public sealed class DistributionBarItem
{
    public required string Name { get; init; }

    public required int Count { get; init; }

    public required double Percent { get; init; }

    public required string CountText { get; init; }

    public required string ShareText { get; init; }

    public static DistributionBarItem From(DistributionItem item) =>
        new()
        {
            Name = item.Name,
            Count = item.Count,
            Percent = Math.Clamp(item.Share * 100, 0, 100),
            CountText = $"{item.Count} 条",
            ShareText = item.Share.ToString("P1"),
        };
}
