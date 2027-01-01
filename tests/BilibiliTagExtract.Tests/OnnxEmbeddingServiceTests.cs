using BilibiliTagExtract.Core.Embeddings;
using BilibiliTagExtract.Infrastructure.Embeddings;

namespace BilibiliTagExtract.Tests;

public sealed class OnnxEmbeddingServiceTests
{
    [Fact]
    public void Real_model_smoke_test_runs_when_model_directory_is_provided()
    {
        string? directory = Environment.GetEnvironmentVariable("BILITAGE_TEST_MODEL_DIR");
        if (string.IsNullOrWhiteSpace(directory))
        {
            return;
        }

        using var service = new OnnxEmbeddingService(directory);
        float[][] vectors = service.Embed(
            [
                "猫咪在草地上玩耍",
                "小狗在公园里奔跑",
                "今天学习编程和软件架构",
            ],
            TestContext.Current.CancellationToken);

        Assert.Equal(3, vectors.Length);
        Assert.All(vectors, vector => Assert.Equal(service.Dimension, vector.Length));
        Assert.All(vectors, vector => Assert.InRange(VectorMath.Dot(vector, vector), 0.999f, 1.001f));
        float catsDogs = VectorMath.Dot(vectors[0], vectors[1]);
        float catsCode = VectorMath.Dot(vectors[0], vectors[2]);
        Assert.True(catsDogs > catsCode, $"Expected cats/dogs similarity {catsDogs} > cats/code {catsCode}");
    }
}
