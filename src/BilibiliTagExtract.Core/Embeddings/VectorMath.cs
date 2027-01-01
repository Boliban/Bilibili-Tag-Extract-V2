using System.Numerics;

namespace BilibiliTagExtract.Core.Embeddings;

public sealed record EmbeddingVector(long VideoId, float[] Vector);

public sealed record VectorNeighbor(long VideoId, float Similarity);

public static class VectorMath
{
    public static void Normalize(float[] vector)
    {
        ArgumentNullException.ThrowIfNull(vector);
        double sum = 0;
        for (int index = 0; index < vector.Length; index++)
        {
            sum += vector[index] * vector[index];
        }

        double length = Math.Sqrt(sum);
        if (length <= 1e-12 || double.IsNaN(length) || double.IsInfinity(length))
        {
            return;
        }

        float scale = (float)(1.0 / length);
        for (int index = 0; index < vector.Length; index++)
        {
            vector[index] *= scale;
        }
    }

    public static float Dot(float[] left, float[] right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        if (left.Length != right.Length)
        {
            throw new ArgumentException("向量维度不一致。", nameof(right));
        }

        int index = 0;
        float sum = 0;
        if (Vector.IsHardwareAccelerated && left.Length >= Vector<float>.Count)
        {
            Vector<float> accumulator = Vector<float>.Zero;
            int width = Vector<float>.Count;
            for (; index <= left.Length - width; index += width)
            {
                accumulator += new Vector<float>(left, index) * new Vector<float>(right, index);
            }

            sum = Vector.Sum(accumulator);
        }

        for (; index < left.Length; index++)
        {
            sum += left[index] * right[index];
        }

        return sum;
    }

    /// <summary>
    /// Exact cosine top-k for normalized vectors. Ties are resolved by ascending video ID
    /// so repeated queries are deterministic.
    /// </summary>
    public static IReadOnlyList<VectorNeighbor> TopK(
        IReadOnlyList<EmbeddingVector> vectors,
        float[] query,
        int k,
        long? excludeVideoId = null)
    {
        ArgumentNullException.ThrowIfNull(vectors);
        ArgumentNullException.ThrowIfNull(query);
        if (k <= 0)
        {
            return Array.Empty<VectorNeighbor>();
        }

        var top = new List<VectorNeighbor>(k + 1);
        foreach (EmbeddingVector candidate in vectors)
        {
            if (excludeVideoId.HasValue && candidate.VideoId == excludeVideoId.Value)
            {
                continue;
            }

            if (candidate.Vector.Length != query.Length)
            {
                continue;
            }

            var item = new VectorNeighbor(candidate.VideoId, Dot(query, candidate.Vector));
            int insertion = 0;
            while (insertion < top.Count && Compare(top[insertion], item) <= 0)
            {
                insertion++;
            }

            if (insertion < k)
            {
                top.Insert(insertion, item);
            }

            if (top.Count > k)
            {
                top.RemoveAt(top.Count - 1);
            }
        }

        return top;
    }

    private static int Compare(VectorNeighbor left, VectorNeighbor right)
    {
        int score = right.Similarity.CompareTo(left.Similarity);
        return score != 0 ? score : left.VideoId.CompareTo(right.VideoId);
    }
}
