using BilibiliTagExtract.Infrastructure.Classification;
using BilibiliTagExtract.Infrastructure.Embeddings;
using BilibiliTagExtract.Infrastructure.Llm;
using BilibiliTagExtract.Infrastructure.Retrieval;
using BilibiliTagExtract.Infrastructure.Storage;
using BilibiliTagExtract.Infrastructure.Training;

namespace BilibiliTagExtract.App.Services;

/// <summary>Composition root for infrastructure services used by the view models.</summary>
public sealed class AppServices
{
    public const string EmbeddingModelSettingKey = "embedding.model_dir";
    public const string LlmBaseUrlSettingKey = "llm.base_url";
    public const string LlmModelSettingKey = "llm.model";
    public const string LlmBatchSizeSettingKey = "llm.batch_size";
    public const string LlmExtraPromptSettingKey = "llm.extra_prompt";
    public const string VideoLibraryViewSettingKey = "ui.video_library_view";
    public const string VectorMapEnabledSettingKey = "ui.vector_map_enabled";
    public const string VectorMapMaxPointsSettingKey = "ui.vector_map_max_points";
    public const string DefaultLlmBaseUrl = "https://api.deepseek.com";
    public const string DefaultLlmModel = "deepseek-flash";
    public const int DefaultLlmBatchSize = 5;
    public const int DefaultVectorMapMaxPoints = 1500;

    public AppServices(string? dataDirectory = null)
    {
        Store = new BilibiliStore(dataDirectory ?? AppPaths.GetWritableDataDirectory());
        Store.Initialize();
        VectorSearch = new VectorSearchService(Store);
        Http = new HttpClient(new SocketsHttpHandler
        {
            MaxConnectionsPerServer = 8,
            MaxAutomaticRedirections = 5,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            ConnectTimeout = TimeSpan.FromSeconds(15),
        })
        {
            Timeout = TimeSpan.FromSeconds(180),
        };
        Training = new TrainingService(Store, Path.Combine(Store.DataDirectory, "models"));
        CoverImages = new CoverImageProvider(Http);
    }

    public BilibiliStore Store { get; }

    public VectorSearchService VectorSearch { get; }

    public TrainingService Training { get; }

    public CoverImageProvider CoverImages { get; }

    public HttpClient Http { get; }

    /// <summary>Session-only API key. It is never written to SQLite or logs.</summary>
    public string? SessionLlmApiKey { get; set; }

    public string? ResolveEmbeddingModelDirectory() =>
        EmbeddingModelLocator.Resolve(Store.GetSetting(EmbeddingModelSettingKey), Store.DataDirectory);

    public string GetEmbeddingModelStatus()
    {
        string? directory = ResolveEmbeddingModelDirectory();
        return directory is null
            ? "未找到模型。请下载 BGE-small-zh-v1.5 的 ONNX 文件，并在设置中填写模型目录。"
            : $"已找到模型：{directory}";
    }

    public string GetActiveEmbeddingModelId()
    {
        string? directory = ResolveEmbeddingModelDirectory();
        if (directory is null)
        {
            return "bge-small-zh-v1.5-q8";
        }

        var service = new OnnxEmbeddingService(directory);
        return service.ModelId;
    }

    public OnnxEmbeddingService CreateEmbeddingService()
    {
        string? directory = ResolveEmbeddingModelDirectory();
        if (directory is null)
        {
            throw new InvalidOperationException(
                "未找到 embedding 模型。请把 BGE-small-zh-v1.5 的 ONNX 文件放在设置中的模型目录，" +
                $"或设置环境变量 {EmbeddingModelLocator.EnvironmentVariable}。默认目录：{EmbeddingModelLocator.GetDefaultDirectory(Store.DataDirectory)}");
        }

        return new OnnxEmbeddingService(directory);
    }

    public ZeroShotService CreateZeroShotService(OnnxEmbeddingService embedding) => new(Store, embedding);

    public string GetVideoLibraryView() =>
        string.Equals(Store.GetSetting(VideoLibraryViewSettingKey), "list", StringComparison.OrdinalIgnoreCase)
            ? "list"
            : "cards";

    public void SetVideoLibraryView(string viewMode) =>
        Store.SetSetting(
            VideoLibraryViewSettingKey,
            string.Equals(viewMode, "list", StringComparison.OrdinalIgnoreCase) ? "list" : "cards");

    public bool IsVectorMapEnabled =>
        !bool.TryParse(Store.GetSetting(VectorMapEnabledSettingKey), out bool enabled) || enabled;

    public int GetVectorMapMaxPoints()
    {
        string? raw = Store.GetSetting(VectorMapMaxPointsSettingKey);
        return int.TryParse(raw, out int parsed)
            ? Math.Clamp(parsed, 100, 5000)
            : DefaultVectorMapMaxPoints;
    }

    public VectorMapService CreateVectorMapService() => new(Store);

    public string ResolveLlmApiKey()
    {
        if (!string.IsNullOrWhiteSpace(SessionLlmApiKey))
        {
            return SessionLlmApiKey.Trim();
        }

        return Environment.GetEnvironmentVariable("DEEPSEEK_API_KEY")?.Trim() ?? string.Empty;
    }

    public bool HasLlmKey => !string.IsNullOrWhiteSpace(ResolveLlmApiKey());

    public string GetLlmApiKeyStatus() =>
        !string.IsNullOrWhiteSpace(SessionLlmApiKey)
            ? "使用本次会话输入的密钥（不会保存到数据库）"
            : string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DEEPSEEK_API_KEY"))
                ? "未配置 API Key"
                : "检测到环境变量 DEEPSEEK_API_KEY";

    public LlmRunOptions GetLlmOptions()
    {
        string batchRaw = Store.GetSetting(LlmBatchSizeSettingKey) ?? string.Empty;
        int batchSize = int.TryParse(batchRaw, out int parsed) ? Math.Clamp(parsed, 1, 20) : DefaultLlmBatchSize;
        return new LlmRunOptions(
            Store.GetSetting(LlmBaseUrlSettingKey) ?? DefaultLlmBaseUrl,
            Store.GetSetting(LlmModelSettingKey) ?? DefaultLlmModel,
            ResolveLlmApiKey(),
            batchSize,
            Store.GetSetting(LlmExtraPromptSettingKey) ?? string.Empty);
    }

    public LlmClassificationService CreateLlmClassificationService()
    {
        return new LlmClassificationService(
            Store,
            new OpenAiCompatibleLlmClient(Http),
            new CoverImageProvider(Http),
            GetLlmOptions());
    }
}
