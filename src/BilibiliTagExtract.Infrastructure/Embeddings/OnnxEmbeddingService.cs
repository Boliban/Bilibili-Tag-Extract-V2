using System.Text.Json;
using BilibiliTagExtract.Core.Embeddings;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Microsoft.ML.Tokenizers;

namespace BilibiliTagExtract.Infrastructure.Embeddings;

/// <summary>
/// CPU baseline for the BGE-small-zh-v1.5 ONNX export. The model is intentionally not
/// bundled: callers must provide a model directory with vocab.txt and model[_quantized].onnx.
/// </summary>
public sealed class OnnxEmbeddingService : IEmbeddingService, IDisposable
{
    private const int BatchSize = 16;
    private readonly Lazy<Runtime> _runtime;
    private readonly string _modelPath;
    private readonly string _vocabPath;
    private readonly int _maxTokens;

    public OnnxEmbeddingService(string modelDirectory)
    {
        ModelDirectory = Path.GetFullPath(modelDirectory);
        _vocabPath = Path.Combine(ModelDirectory, "vocab.txt");
        string? quantized = Path.Combine(ModelDirectory, "model_quantized.onnx");
        string? full = Path.Combine(ModelDirectory, "model.onnx");
        if (!File.Exists(_vocabPath) || (!File.Exists(quantized) && !File.Exists(full)))
        {
            throw new InvalidOperationException(
                "找不到可用的 embedding 模型文件。目录中需要 vocab.txt 以及 model_quantized.onnx 或 model.onnx。" +
                $"当前目录：{ModelDirectory}");
        }

        bool isQuantized = File.Exists(quantized);
        _modelPath = isQuantized ? quantized : full;
        ModelId = isQuantized ? "bge-small-zh-v1.5-q8" : "bge-small-zh-v1.5";
        (Dimension, _maxTokens) = ReadConfig(ModelDirectory);
        _runtime = new Lazy<Runtime>(() => new Runtime(_modelPath, _vocabPath), LazyThreadSafetyMode.ExecutionAndPublication);
    }

    public string ModelId { get; }

    public int Dimension { get; }

    public string ModelDirectory { get; }

    public float[][] Embed(IReadOnlyList<string> texts, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(texts);
        if (texts.Count == 0)
        {
            return [];
        }

        Runtime runtime = _runtime.Value;
        var tokenized = new List<(int OriginalIndex, IReadOnlyList<int> Ids)>(texts.Count);
        for (int index = 0; index < texts.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            IReadOnlyList<int> ids = runtime.Tokenizer.EncodeToIds(
                texts[index] ?? string.Empty,
                _maxTokens,
                addSpecialTokens: true,
                out _,
                out _,
                considerPreTokenization: true,
                considerNormalization: true);
            tokenized.Add((index, ids));
        }

        float[][] result = new float[texts.Count][];
        foreach (var batch in tokenized
                     .OrderBy(item => item.Ids.Count)
                     .Chunk(BatchSize))
        {
            cancellationToken.ThrowIfCancellationRequested();
            int maxLength = batch.Max(item => item.Ids.Count);
            var inputIds = new DenseTensor<long>(new[] { batch.Length, maxLength });
            var attentionMask = new DenseTensor<long>(new[] { batch.Length, maxLength });
            var tokenTypeIds = new DenseTensor<long>(new[] { batch.Length, maxLength });
            for (int row = 0; row < batch.Length; row++)
            {
                IReadOnlyList<int> ids = batch[row].Ids;
                for (int column = 0; column < maxLength; column++)
                {
                    inputIds[row, column] = column < ids.Count ? ids[column] : 0;
                    attentionMask[row, column] = column < ids.Count ? 1 : 0;
                    tokenTypeIds[row, column] = 0;
                }
            }

            using IDisposableReadOnlyCollection<DisposableNamedOnnxValue> outputs = runtime.Session.Run(
            [
                NamedOnnxValue.CreateFromTensor("input_ids", inputIds),
                NamedOnnxValue.CreateFromTensor("attention_mask", attentionMask),
                NamedOnnxValue.CreateFromTensor("token_type_ids", tokenTypeIds),
            ]);

            Tensor<float> hidden = outputs.First(output => output.Name == "last_hidden_state").AsTensor<float>();
            for (int row = 0; row < batch.Length; row++)
            {
                float[] vector = new float[Dimension];
                for (int dimension = 0; dimension < Dimension; dimension++)
                {
                    vector[dimension] = hidden[row, 0, dimension];
                }

                VectorMath.Normalize(vector);
                result[batch[row].OriginalIndex] = vector;
            }
        }

        return result;
    }

    public void Dispose()
    {
        if (_runtime.IsValueCreated)
        {
            _runtime.Value.Dispose();
        }
    }

    private static (int Dimension, int MaxTokens) ReadConfig(string modelDirectory)
    {
        string configPath = Path.Combine(modelDirectory, "config.json");
        int dimension = 512;
        int maxTokens = 512;
        if (File.Exists(configPath))
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(configPath));
            JsonElement root = document.RootElement;
            if (root.TryGetProperty("hidden_size", out JsonElement hidden) && hidden.TryGetInt32(out int hiddenSize))
            {
                dimension = hiddenSize;
            }

            if (root.TryGetProperty("max_position_embeddings", out JsonElement positions) && positions.TryGetInt32(out int maxPositions))
            {
                maxTokens = maxPositions;
            }
        }

        if (dimension <= 0 || maxTokens <= 0)
        {
            throw new InvalidDataException("embedding 模型 config.json 的维度或最大长度无效。");
        }

        return (dimension, maxTokens);
    }

    private sealed class Runtime : IDisposable
    {
        public Runtime(string modelPath, string vocabPath)
        {
            var options = new BertOptions
            {
                LowerCaseBeforeTokenization = false,
                ApplyBasicTokenization = true,
                IndividuallyTokenizeCjk = true,
                RemoveNonSpacingMarks = false,
                SplitOnSpecialTokens = true,
            };
            Tokenizer = BertTokenizer.Create(vocabPath, options);
            var sessionOptions = new SessionOptions
            {
                IntraOpNumThreads = Math.Clamp(Environment.ProcessorCount, 1, 8),
                InterOpNumThreads = 1,
                GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
            };
            Session = new InferenceSession(modelPath, sessionOptions);
        }

        public BertTokenizer Tokenizer { get; }

        public InferenceSession Session { get; }

        public void Dispose() => Session.Dispose();
    }
}
