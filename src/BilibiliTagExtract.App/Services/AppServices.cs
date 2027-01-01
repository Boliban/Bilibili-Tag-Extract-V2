using BilibiliTagExtract.Infrastructure.Classification;
using BilibiliTagExtract.Infrastructure.Embeddings;
using BilibiliTagExtract.Infrastructure.Retrieval;
using BilibiliTagExtract.Infrastructure.Storage;

namespace BilibiliTagExtract.App.Services;

/// <summary>Composition root for infrastructure services used by the view models.</summary>
public sealed class AppServices
{
    public const string EmbeddingModelSettingKey = "embedding.model_dir";

    public AppServices(string? dataDirectory = null)
    {
        Store = new BilibiliStore(dataDirectory ?? AppPaths.GetDataDirectory());
        Store.Initialize();
        VectorSearch = new VectorSearchService(Store);
    }

    public BilibiliStore Store { get; }

    public VectorSearchService VectorSearch { get; }

    public string? ResolveEmbeddingModelDirectory() =>
        EmbeddingModelLocator.Resolve(Store.GetSetting(EmbeddingModelSettingKey));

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
                $"或设置环境变量 {EmbeddingModelLocator.EnvironmentVariable}。默认目录：{EmbeddingModelLocator.DefaultDirectory}");
        }

        return new OnnxEmbeddingService(directory);
    }

    public ZeroShotService CreateZeroShotService(OnnxEmbeddingService embedding) => new(Store, embedding);
}
