using BilibiliTagExtract.App.Services;
using BilibiliTagExtract.Infrastructure.Embeddings;
using BilibiliTagExtract.Infrastructure.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BilibiliTagExtract.App.ViewModels;

public sealed partial class SettingsViewModel(AppServices services) : PageViewModel
{
    public override string Eyebrow => "SETTINGS";

    public override string Title => "设置";

    public override string Description => "配置本地数据目录和 embedding 模型位置。密钥不会写入数据库或仓库。";

    public string DataDirectory => services.Store.DataDirectory;

    public string EmbeddingDefaultDirectory => EmbeddingModelLocator.DefaultDirectory;

    [ObservableProperty]
    public partial string EmbeddingModelPath { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EmbeddingModelStatus { get; set; } = string.Empty;

    public override Task RefreshAsync()
    {
        EmbeddingModelPath = services.Store.GetSetting(AppServices.EmbeddingModelSettingKey)
            ?? services.ResolveEmbeddingModelDirectory()
            ?? EmbeddingModelLocator.DefaultDirectory;
        EmbeddingModelStatus = services.GetEmbeddingModelStatus();
        return Task.CompletedTask;
    }

    [RelayCommand]
    private async Task SaveEmbeddingModelAsync()
    {
        await RunBusyAsync(async (cancellationToken, _) =>
        {
            string path = EmbeddingModelPath.Trim();
            await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!EmbeddingModelLocator.IsUsableDirectory(path))
                {
                    throw new InvalidOperationException(
                        "该目录缺少 vocab.txt 和 model.onnx（或 model_quantized.onnx）。" +
                        "支持 BGE-small-zh-v1.5 的 ONNX 导出。");
                }

                services.Store.SetSetting(AppServices.EmbeddingModelSettingKey, path);
            }, cancellationToken);
            EmbeddingModelPath = path;
            EmbeddingModelStatus = services.GetEmbeddingModelStatus();
            StatusMessage = "embedding 模型目录已保存。";
        });
    }
}
