using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BilibiliTagExtract.Core.Embeddings;
using BilibiliTagExtract.Core.Models;
using BilibiliTagExtract.Infrastructure.Storage;
using Microsoft.ML;
using Microsoft.ML.Data;

namespace BilibiliTagExtract.Infrastructure.Training;

public sealed record TrainingRunResult(
    string Version,
    int SampleCount,
    int CategoryCount,
    int TrainingCount,
    int ValidationCount,
    int TestCount,
    double Accuracy,
    double MacroF1,
    string ArtifactPath);

public sealed record ApplyModelResult(int VideosProcessed, int LabelsWritten);

/// <summary>
/// Trains a small multinomial linear head on frozen embeddings. Only manual and LLM
/// labels are training truth; model/zero-shot/similarity predictions are excluded.
/// </summary>
public sealed class TrainingService(BilibiliStore store, string modelsDirectory)
{
    private readonly string _modelsDirectory = Path.GetFullPath(modelsDirectory);

    public IReadOnlyList<TrainingExample> GetEligibleExamples(string embeddingModelId) =>
        store.GetTrainingExamples(embeddingModelId);

    public TrainingRunResult Train(
        string embeddingModelId,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        IReadOnlyList<TrainingExample> examples = store.GetTrainingExamples(embeddingModelId);
        if (examples.Count == 0)
        {
            throw new InvalidOperationException(
                "没有可用于训练的标签。分类头只使用人工标签或 LLM 暂定标签，并且这些视频必须已有 embedding。");
        }

        var byCategory = examples.GroupBy(example => example.CategoryId).ToArray();
        if (byCategory.Length < 2)
        {
            throw new InvalidOperationException("至少需要两个类别才可训练分类头。");
        }

        string[] tooSmall = byCategory
            .Where(group => group.Count() < 3)
            .Select(group => group.First().CategoryName)
            .ToArray();
        if (tooSmall.Length > 0)
        {
            throw new InvalidOperationException(
                $"以下训练类别样本少于 3 条：{string.Join("、", tooSmall)}。请补充 LLM 标注或人工标签。");
        }

        int dimension = examples[0].Vector.Length;
        if (dimension != 512 || examples.Any(example => example.Vector.Length != 512))
        {
            throw new InvalidOperationException(
                "当前分类头只支持 512 维的 BGE-small-zh-v1.5 向量。请确认样本来自该模型并重新生成 embedding。");
        }

        cancellationToken.ThrowIfCancellationRequested();
        progress?.Report("正在划分训练、验证与测试集…");
        var training = new List<TrainingExample>();
        var validation = new List<TrainingExample>();
        var testing = new List<TrainingExample>();
        foreach (IGrouping<string, TrainingExample> group in byCategory)
        {
            List<TrainingExample> shuffled = group
                .OrderBy(example => DeterministicOrder(example.VideoId))
                .ThenBy(example => example.VideoId)
                .ToList();
            int testCount = Math.Max(1, (int)Math.Round(shuffled.Count * 0.2));
            List<TrainingExample> test = shuffled.Take(testCount).ToList();
            List<TrainingExample> remaining = shuffled.Skip(testCount).ToList();
            int validationCount = remaining.Count >= 3 ? Math.Max(1, (int)Math.Round(shuffled.Count * 0.2)) : 0;
            List<TrainingExample> validationPart = remaining.Take(validationCount).ToList();
            List<TrainingExample> train = remaining.Skip(validationCount).ToList();
            if (train.Count == 0)
            {
                throw new InvalidOperationException($"类别“{group.First().CategoryName}”在切分后没有训练样本。");
            }

            training.AddRange(train);
            validation.AddRange(validationPart);
            testing.AddRange(test);
        }

        var mlContext = new MLContext(seed: 20270101);
        TrainingRow[] trainRows = training.Select(ToRow).ToArray();
        TrainingRow[] testRows = testing.Select(ToRow).ToArray();
        IDataView trainData = mlContext.Data.LoadFromEnumerable(trainRows);
        IDataView testData = mlContext.Data.LoadFromEnumerable(testRows);
        progress?.Report($"正在训练线性分类头（{training.Count} 条训练样本）…");
        cancellationToken.ThrowIfCancellationRequested();

        var pipeline = mlContext.Transforms.CopyColumns("TrueLabel", nameof(TrainingRow.Label))
            .Append(mlContext.Transforms.Conversion.MapValueToKey(nameof(TrainingRow.Label)))
            .Append(mlContext.MulticlassClassification.Trainers.SdcaMaximumEntropy(
                labelColumnName: nameof(TrainingRow.Label),
                featureColumnName: nameof(TrainingRow.Features)))
            .Append(mlContext.Transforms.Conversion.MapKeyToValue("PredictedLabel"));
        ITransformer model = pipeline.Fit(trainData);

        progress?.Report("正在计算测试集指标…");
        IDataView scored = model.Transform(testData);
        List<PredictionRow> predictions = mlContext.Data
            .CreateEnumerable<PredictionRow>(scored, reuseRowObject: false)
            .ToList();
        (double accuracy, double macroF1) = CalculateMetrics(predictions);

        cancellationToken.ThrowIfCancellationRequested();
        Directory.CreateDirectory(_modelsDirectory);
        string version = "model-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) +
                         "-" + Guid.NewGuid().ToString("N")[..6];
        string artifactPath = Path.Combine(_modelsDirectory, "classifier-" + version + ".zip");
        using (FileStream stream = File.Create(artifactPath))
        {
            mlContext.Model.Save(model, trainData.Schema, stream);
        }

        string artifactHash = ComputeFileHash(artifactPath);
        string categoryHash = ComputeCategorySetHash(store.GetCategories());
        string datasetHash = ComputeDatasetHash(examples, embeddingModelId);
        string metricsJson = JsonSerializer.Serialize(new
        {
            accuracy,
            macroF1,
            sampleCount = examples.Count,
            trainingCount = training.Count,
            validationCount = validation.Count,
            testCount = testing.Count,
            categoryCount = byCategory.Length,
        });
        long id = store.AddModelArtifact(
            version,
            artifactPath,
            embeddingModelId,
            categoryHash,
            accuracy,
            macroF1,
            examples.Count,
            byCategory.Length,
            artifactHash,
            datasetHash,
            metricsJson);
        store.SetActiveModelArtifact(id);
        progress?.Report("分类头训练完成并已设为当前模型。");
        return new TrainingRunResult(
            version,
            examples.Count,
            byCategory.Length,
            training.Count,
            validation.Count,
            testing.Count,
            accuracy,
            macroF1,
            artifactPath);
    }

    /// <summary>Applies the active model to all embedded videos without overwriting manual or LLM labels.</summary>
    public ApplyModelResult ApplyActiveModel(
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ModelArtifactRow artifact = store.GetActiveModelArtifact()
            ?? throw new InvalidOperationException("还没有可用的分类头，请先训练。");
        if (!File.Exists(artifact.ArtifactPath))
        {
            throw new InvalidOperationException($"分类头文件不存在：{artifact.ArtifactPath}");
        }

        var mlContext = new MLContext(seed: 20270101);
        ITransformer model = mlContext.Model.Load(artifact.ArtifactPath, out _);
        var engine = mlContext.Model.CreatePredictionEngine<TrainingRow, PredictionRow>(model);
        Dictionary<string, string> nameToId = store.GetCategories()
            .ToDictionary(category => category.Name, category => category.Id, StringComparer.Ordinal);
        IReadOnlyList<StoredEmbedding> embeddings = store.GetEmbeddings(artifact.EmbeddingModelId);
        int processed = 0;
        int written = 0;
        foreach (StoredEmbedding embedding in embeddings)
        {
            cancellationToken.ThrowIfCancellationRequested();
            PredictionRow prediction = engine.Predict(new TrainingRow
            {
                Features = embedding.Vector,
                Label = string.Empty,
            });
            processed++;
            if (string.IsNullOrWhiteSpace(prediction.PredictedLabel) ||
                !nameToId.TryGetValue(prediction.PredictedLabel, out string? categoryId))
            {
                continue;
            }

            written += store.SetAutomaticLabel(
                embedding.VideoId,
                categoryId,
                LabelOrigin.Model,
                score: null,
                sourceRef: "model:" + artifact.Version);
            if (processed % 500 == 0)
            {
                progress?.Report($"正在应用分类头 {processed}/{embeddings.Count}…");
            }
        }

        progress?.Report("分类头已应用。人工与 LLM 标签保持不变。");
        return new ApplyModelResult(processed, written);
    }

    private static TrainingRow ToRow(TrainingExample example) =>
        new() { Features = example.Vector, Label = example.CategoryName };

    private static (double Accuracy, double MacroF1) CalculateMetrics(IReadOnlyList<PredictionRow> rows)
    {
        if (rows.Count == 0)
        {
            return (0, 0);
        }

        int correct = rows.Count(row => string.Equals(row.TrueLabel, row.PredictedLabel, StringComparison.Ordinal));
        double accuracy = (double)correct / rows.Count;
        string[] labels = rows.Select(row => row.TrueLabel)
            .Concat(rows.Select(row => row.PredictedLabel))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var f1s = new List<double>(labels.Length);
        foreach (string label in labels)
        {
            int truePositive = rows.Count(row => row.TrueLabel == label && row.PredictedLabel == label);
            int falsePositive = rows.Count(row => row.TrueLabel != label && row.PredictedLabel == label);
            int falseNegative = rows.Count(row => row.TrueLabel == label && row.PredictedLabel != label);
            double precision = truePositive + falsePositive == 0 ? 0 : (double)truePositive / (truePositive + falsePositive);
            double recall = truePositive + falseNegative == 0 ? 0 : (double)truePositive / (truePositive + falseNegative);
            f1s.Add(precision + recall == 0 ? 0 : 2 * precision * recall / (precision + recall));
        }

        return (accuracy, f1s.Count == 0 ? 0 : f1s.Average());
    }

    private static int DeterministicOrder(long videoId)
    {
        byte[] bytes = SHA256.HashData(Encoding.UTF8.GetBytes("20270101:" + videoId.ToString(CultureInfo.InvariantCulture)));
        return BitConverter.ToInt32(bytes, 0) & 0x7fffffff;
    }

    private static string ComputeCategorySetHash(IReadOnlyList<Core.Categories.CategoryDefinition> categories)
    {
        string text = string.Join(
            "\n",
            categories.OrderBy(category => category.Id, StringComparer.Ordinal)
                .Select(category => $"{category.Id}|{category.Name}|{category.Description}|{category.SortOrder}"));
        return EmbeddingTextBuilder.ComputeSha256(text);
    }

    private static string ComputeDatasetHash(IReadOnlyList<TrainingExample> examples, string embeddingModelId)
    {
        var builder = new StringBuilder(embeddingModelId);
        foreach (TrainingExample example in examples.OrderBy(example => example.VideoId))
        {
            builder.Append('\n').Append(example.VideoId).Append('|').Append(example.CategoryId).Append('|');
            builder.Append(Convert.ToHexString(SHA256.HashData(VectorBlob.Serialize(example.Vector))));
        }

        return EmbeddingTextBuilder.ComputeSha256(builder.ToString());
    }

    private static string ComputeFileHash(string path)
    {
        using FileStream stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    public sealed class TrainingRow
    {
        [VectorType(512)]
        public float[] Features { get; set; } = [];

        public string Label { get; set; } = string.Empty;
    }

    public sealed class PredictionRow
    {
        public string TrueLabel { get; set; } = string.Empty;

        public string PredictedLabel { get; set; } = string.Empty;

        public float[] Score { get; set; } = [];
    }
}
