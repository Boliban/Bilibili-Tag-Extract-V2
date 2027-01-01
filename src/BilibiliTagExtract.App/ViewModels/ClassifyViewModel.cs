using BilibiliTagExtract.App.Services;
using BilibiliTagExtract.Core.Models;
using BilibiliTagExtract.Infrastructure.Classification;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BilibiliTagExtract.App.ViewModels;

public sealed partial class ClassifyViewModel(AppServices services) : PageViewModel
{
    public override string Eyebrow => "CLASSIFY";

    public override string Title => "智能分类";

    public override string Description => "先用 embedding 生成向量并零样本分类；LLM 多模态标注和分类头将在后续接入。";

    [ObservableProperty]
    public partial string LibrarySummary { get; set; } = "尚未加载";

    public override Task RefreshAsync()
    {
        UpdateSummary();
        return Task.CompletedTask;
    }

    [RelayCommand]
    private async Task RunZeroShotAsync()
    {
        await RunBusyAsync(async (cancellationToken, progress) =>
        {
            ZeroShotRunResult result = await Task.Run(() =>
            {
                using var embedding = services.CreateEmbeddingService();
                var service = services.CreateZeroShotService(embedding);
                return service.Run(progress, cancellationToken);
            }, cancellationToken);
            UpdateSummary();
            StatusMessage =
                $"完成：处理 {result.VideosProcessed} 条视频，新建向量 {result.NewEmbeddings} 条，复用 {result.ReusedEmbeddings} 条，写入零样本标签 {result.LabelsWritten} 条。";
        });
    }

    private void UpdateSummary()
    {
        LibraryStats stats = services.Store.GetStats(services.GetActiveEmbeddingModelId());
        LibrarySummary =
            $"视频 {stats.VideoCount} 条 · 已有向量 {stats.EmbeddedCount} 条 · 已有标签 {stats.LabeledCount} 条 · 类别 {stats.CategoryCount} 个";
    }
}
