using BilibiliTagExtract.Core.Embeddings;

namespace BilibiliTagExtract.Tests;

public sealed class VectorMathTests
{
    [Fact]
    public void Normalize_makes_unit_vector()
    {
        float[] vector = [3f, 4f];
        VectorMath.Normalize(vector);
        Assert.InRange(MathF.Sqrt(vector[0] * vector[0] + vector[1] * vector[1]), 0.9999f, 1.0001f);
        Assert.InRange(vector[0], 0.5999f, 0.6001f);
    }

    [Fact]
    public void TopK_excludes_self_and_orders_by_similarity_then_id()
    {
        var vectors = new[]
        {
            new EmbeddingVector(1, [1f, 0f]),
            new EmbeddingVector(2, [1f, 0f]),
            new EmbeddingVector(3, [0.5f, 0.5f]),
            new EmbeddingVector(4, [0f, 1f]),
        };

        IReadOnlyList<VectorNeighbor> top = VectorMath.TopK(vectors, [1f, 0f], 2, excludeVideoId: 1);

        Assert.Equal([2L, 3L], top.Select(item => item.VideoId));
        Assert.Equal(1f, top[0].Similarity, 4);
        Assert.Equal(0.5f, top[1].Similarity, 4);
    }

    [Fact]
    public void Dot_rejects_mismatched_dimensions()
    {
        Assert.Throws<ArgumentException>(() => VectorMath.Dot([1f], [1f, 2f]));
    }
}
