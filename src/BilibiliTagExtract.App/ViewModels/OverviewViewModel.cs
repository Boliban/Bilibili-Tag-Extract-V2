using BilibiliTagExtract.App.Services;
using BilibiliTagExtract.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BilibiliTagExtract.App.ViewModels;

public sealed partial class OverviewViewModel(AppServices services) : PageViewModel
{
    public override string Eyebrow => "WORKBENCH";

    public override string Title => "总览";

    public override string Description => "从 V1 合并文件开始，建立自己的视频分类体系。";

    [ObservableProperty]
    public partial int VideoCount { get; set; }

    [ObservableProperty]
    public partial int CategoryCount { get; set; }

    [ObservableProperty]
    public partial int VectorCount { get; set; }

    [ObservableProperty]
    public partial string LlmStatus { get; set; } = "待接入";

    public override Task RefreshAsync()
    {
        LibraryStats stats = services.Store.GetStats(services.GetActiveEmbeddingModelId());
        VideoCount = stats.VideoCount;
        CategoryCount = stats.CategoryCount;
        VectorCount = stats.EmbeddedCount;
        LlmStatus = services.HasLlmKey ? "已配置" : "需密钥";
        return Task.CompletedTask;
    }
}
