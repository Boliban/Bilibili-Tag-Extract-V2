using BilibiliTagExtract.App.Services;
using BilibiliTagExtract.Infrastructure.Storage;
using BilibiliTagExtract.Infrastructure.Training;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BilibiliTagExtract.App.ViewModels;

public sealed partial class TrainingViewModel(AppServices services) : PageViewModel
{
    public override string Eyebrow => "TRAIN";

    public override string Title => "模型训练";

    public override string Description => "用 LLM 暂定标签和人工标签训练轻量分类头，保留测试指标和版本；预测不会覆盖人工或 LLM 标签。";

    [ObservableProperty]
    public partial string EligibleSummary { get; set; } = "尚未加载";

    [ObservableProperty]
    public partial string AccuracyText { get; set; } = "—";

    [ObservableProperty]
    public partial string MacroF1Text { get; set; } = "—";

    [ObservableProperty]
    public partial string SampleCountText { get; set; } = "0";

    [ObservableProperty]
    public partial string ModelVersionText { get; set; } = "无";

    [ObservableProperty]
    public partial bool HasModel { get; set; }

    public override Task RefreshAsync()
    {
        LoadState();
        return Task.CompletedTask;
    }

    [RelayCommand]
    private async Task TrainAsync()
    {
        await RunBusyAsync(async (cancellationToken, progress) =>
        {
            string embeddingModelId = services.GetActiveEmbeddingModelId();
            TrainingRunResult result = await Task.Run(
                () => services.Training.Train(embeddingModelId, progress, cancellationToken),
                cancellationToken);
            LoadState();
            StatusMessage =
                $"训练完成：{result.SampleCount} 条样本（训练 {result.TrainingCount}、验证 {result.ValidationCount}、测试 {result.TestCount}）；" +
                $"测试准确率 {result.Accuracy:P1}，宏平均 F1 {result.MacroF1:P1}。模型 {result.Version} 已设为当前模型。";
        });
    }

    [RelayCommand]
    private async Task ApplyModelAsync()
    {
        await RunBusyAsync(async (cancellationToken, progress) =>
        {
            ApplyModelResult result = await Task.Run(
                () => services.Training.ApplyActiveModel(progress, cancellationToken),
                cancellationToken);
            LoadState();
            StatusMessage =
                $"已对 {result.VideosProcessed} 条有向量的视频应用分类头；写入 {result.LabelsWritten} 条自动标签（不会覆盖人工或 LLM 标签）。";
        });
    }

    private void LoadState()
    {
        string embeddingModelId = services.GetActiveEmbeddingModelId();
        IReadOnlyList<TrainingExample> examples = services.Training.GetEligibleExamples(embeddingModelId);
        int categoryCount = examples.Select(example => example.CategoryId).Distinct(StringComparer.Ordinal).Count();
        EligibleSummary =
            $"当前 embedding 模型下可训练样本 {examples.Count} 条，覆盖 {categoryCount} 个类别。只统计存在向量的人工/LLM 标签；每个类别至少需要 3 条。";

        ModelArtifactRow? artifact = services.Store.GetActiveModelArtifact();
        HasModel = artifact is not null;
        if (artifact is null)
        {
            AccuracyText = "—";
            MacroF1Text = "—";
            SampleCountText = "0";
            ModelVersionText = "无";
            return;
        }

        AccuracyText = artifact.Accuracy.ToString("P1");
        MacroF1Text = artifact.MacroF1.ToString("P1");
        SampleCountText = artifact.SampleCount.ToString();
        ModelVersionText = artifact.Version;
    }
}
