using BilibiliTagExtract.App.Services;
using BilibiliTagExtract.Core.Models;
using BilibiliTagExtract.Infrastructure.Classification;
using BilibiliTagExtract.Infrastructure.Llm;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BilibiliTagExtract.App.ViewModels;

public sealed partial class ClassifyViewModel(AppServices services) : PageViewModel
{
    public override string Eyebrow => "CLASSIFY";

    public override string Title => "智能分类";

    public override string Description => "用 embedding 零样本分类，或通过 v3-vision 调用多模态 LLM 标注；分类头在模型训练页管理。";

    [ObservableProperty]
    public partial string LibrarySummary { get; set; } = "尚未加载";

    [ObservableProperty]
    public partial string LlmKeyStatus { get; set; } = string.Empty;

    public VectorMapViewModel Map { get; } = new(services);

    public override async Task RefreshAsync()
    {
        LlmKeyStatus = services.GetLlmApiKeyStatus();
        UpdateSummary();
        await Map.RefreshAsync();
    }

    [RelayCommand]
    private async Task RunLlmAsync()
    {
        await RunBusyAsync(async (cancellationToken, progress) =>
        {
            LlmRunResult result = await services.CreateLlmClassificationService()
                .RunAsync(progress, cancellationToken);
            UpdateSummary();
            LlmKeyStatus = services.GetLlmApiKeyStatus();
            await Map.RefreshAsync();
            string message =
                $"LLM 完成：检查 {result.Considered} 条，缓存命中 {result.CacheHits}，API 处理 {result.ApiVideos}，" +
                $"请求 {result.ApiRequests} 次，写入标签 {result.LabelsWritten}，失败 {result.Failed}，使用封面 {result.CoversUsed}。";
            if (result.Errors.Count > 0)
            {
                message += " 首个错误：" + result.Errors[0];
            }

            StatusMessage = message;
        });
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
            await Map.RefreshAsync();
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
