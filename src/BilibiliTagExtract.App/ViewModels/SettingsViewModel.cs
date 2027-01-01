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

    public override string Description => "配置 embedding 模型与 LLM 接口。API Key 只从环境变量或本次会话读取，不写入数据库或仓库。";

    public string DataDirectory => services.Store.DataDirectory;

    public string EmbeddingDefaultDirectory => EmbeddingModelLocator.GetDefaultDirectory(services.Store.DataDirectory);

    [ObservableProperty]
    public partial string EmbeddingModelPath { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EmbeddingModelStatus { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string LlmBaseUrl { get; set; } = AppServices.DefaultLlmBaseUrl;

    [ObservableProperty]
    public partial string LlmModel { get; set; } = AppServices.DefaultLlmModel;

    [ObservableProperty]
    public partial string LlmBatchSize { get; set; } = AppServices.DefaultLlmBatchSize.ToString();

    [ObservableProperty]
    public partial string LlmExtraPrompt { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SessionLlmApiKey { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string LlmKeyStatus { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool UseSmallVideoList { get; set; }

    [ObservableProperty]
    public partial bool ShowVectorMap { get; set; } = true;

    [ObservableProperty]
    public partial string VectorMapMaxPoints { get; set; } = AppServices.DefaultVectorMapMaxPoints.ToString();

    public override Task RefreshAsync()
    {
        EmbeddingModelPath = services.Store.GetSetting(AppServices.EmbeddingModelSettingKey)
            ?? services.ResolveEmbeddingModelDirectory()
            ?? EmbeddingDefaultDirectory;
        EmbeddingModelStatus = services.GetEmbeddingModelStatus();
        LlmBaseUrl = services.Store.GetSetting(AppServices.LlmBaseUrlSettingKey) ?? AppServices.DefaultLlmBaseUrl;
        LlmModel = services.Store.GetSetting(AppServices.LlmModelSettingKey) ?? AppServices.DefaultLlmModel;
        LlmBatchSize = (services.Store.GetSetting(AppServices.LlmBatchSizeSettingKey) ?? AppServices.DefaultLlmBatchSize.ToString());
        LlmExtraPrompt = services.Store.GetSetting(AppServices.LlmExtraPromptSettingKey) ?? string.Empty;
        SessionLlmApiKey = services.SessionLlmApiKey ?? string.Empty;
        LlmKeyStatus = services.GetLlmApiKeyStatus();
        UseSmallVideoList = services.GetVideoLibraryView() == "list";
        ShowVectorMap = services.IsVectorMapEnabled;
        VectorMapMaxPoints = services.GetVectorMapMaxPoints().ToString();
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

    [RelayCommand]
    private async Task SaveLlmSettingsAsync()
    {
        if (!int.TryParse(LlmBatchSize, out int batchSize) || batchSize < 1 || batchSize > 20)
        {
            StatusMessage = "错误：每请求条数必须是 1 到 20 的整数。";
            return;
        }

        if (!Uri.TryCreate(LlmBaseUrl.Trim(), UriKind.Absolute, out Uri? uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp) ||
            (uri.Scheme == Uri.UriSchemeHttp && !uri.IsLoopback))
        {
            StatusMessage = "错误：Base URL 必须是 HTTPS；HTTP 仅允许 localhost/回环地址。";
            return;
        }

        await RunBusyAsync(async (cancellationToken, _) =>
        {
            await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                services.Store.SetSetting(AppServices.LlmBaseUrlSettingKey, LlmBaseUrl.Trim());
                services.Store.SetSetting(AppServices.LlmModelSettingKey, LlmModel.Trim());
                services.Store.SetSetting(AppServices.LlmBatchSizeSettingKey, batchSize.ToString());
                services.Store.SetSetting(AppServices.LlmExtraPromptSettingKey, LlmExtraPrompt.Trim());
            }, cancellationToken);
            services.SessionLlmApiKey = string.IsNullOrWhiteSpace(SessionLlmApiKey) ? null : SessionLlmApiKey.Trim();
            LlmKeyStatus = services.GetLlmApiKeyStatus();
            StatusMessage = "LLM 配置已保存；会话密钥没有写入数据库。";
        });
    }

    [RelayCommand]
    private async Task SaveUiSettingsAsync()
    {
        if (!int.TryParse(VectorMapMaxPoints, out int maxPoints) || maxPoints < 100 || maxPoints > 5000)
        {
            StatusMessage = "错误：向量地图最多点数必须是 100 到 5000 的整数。";
            return;
        }

        await RunBusyAsync(async (cancellationToken, _) =>
        {
            await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                services.SetVideoLibraryView(UseSmallVideoList ? "list" : "cards");
                services.Store.SetSetting(AppServices.VectorMapEnabledSettingKey, ShowVectorMap ? "true" : "false");
                services.Store.SetSetting(AppServices.VectorMapMaxPointsSettingKey, maxPoints.ToString());
            }, cancellationToken);
            VectorMapMaxPoints = maxPoints.ToString();
            StatusMessage = "界面显示设置已保存；返回视频库、智能分类或分析页后生效。";
        });
    }
}
