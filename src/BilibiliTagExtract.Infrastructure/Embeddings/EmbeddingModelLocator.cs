using BilibiliTagExtract.Infrastructure.Storage;

namespace BilibiliTagExtract.Infrastructure.Embeddings;

public static class EmbeddingModelLocator
{
    public const string EnvironmentVariable = "BILITAGE_V2_EMBEDDING_MODEL_DIR";
    public const string DefaultFolderName = "bge-small-zh-v1.5";

    public static string DefaultDirectory =>
        Path.Combine(AppPaths.ModelsDirectory, DefaultFolderName);

    public static string GetDefaultDirectory(string dataDirectory) =>
        Path.Combine(Path.GetFullPath(dataDirectory), "models", DefaultFolderName);

    public static string? Resolve(string? configuredDirectory, string? dataDirectory = null)
    {
        string? environmentDirectory = Environment.GetEnvironmentVariable(EnvironmentVariable);
        var candidates = new List<string?>
        {
            configuredDirectory,
            environmentDirectory,
        };
        if (!string.IsNullOrWhiteSpace(dataDirectory))
        {
            string actualDataDirectory = Path.GetFullPath(dataDirectory);
            candidates.Add(GetDefaultDirectory(actualDataDirectory));
            candidates.Add(Path.Combine(actualDataDirectory, "models"));
        }

        candidates.Add(DefaultDirectory);
        candidates.Add(AppPaths.ModelsDirectory);

        foreach (string? candidate in candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                continue;
            }

            string fullPath = Path.GetFullPath(candidate.Trim());
            if (IsUsableDirectory(fullPath))
            {
                return fullPath;
            }
        }

        return null;
    }

    public static bool IsUsableDirectory(string directory) =>
        Directory.Exists(directory) &&
        File.Exists(Path.Combine(directory, "vocab.txt")) &&
        (File.Exists(Path.Combine(directory, "model_quantized.onnx")) ||
         File.Exists(Path.Combine(directory, "model.onnx")));
}
