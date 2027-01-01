namespace BilibiliTagExtract.Core.Embeddings;

public sealed record EmbeddingMapCoordinate(int Index, double X, double Y);

/// <summary>
/// Deterministic two-dimensional PCA projection for visualization only. The top two
/// principal directions are found by power iteration on X^T X, which costs O(N·d) per
/// iteration and avoids materializing a d×d covariance matrix.
/// </summary>
public static class EmbeddingMapProjector
{
    private const int MaxIterations = 60;
    private const int Seed = 20270101;

    public static IReadOnlyList<EmbeddingMapCoordinate> Project(
        IReadOnlyList<float[]> vectors,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(vectors);
        if (vectors.Count == 0)
        {
            return [];
        }

        int dimension = vectors[0].Length;
        if (dimension == 0 || vectors.Any(vector => vector.Length != dimension))
        {
            throw new ArgumentException("待投影的向量必须具有相同的非零维度。", nameof(vectors));
        }

        if (vectors.Count == 1)
        {
            return [new EmbeddingMapCoordinate(0, 0.5, 0.5)];
        }

        var mean = new double[dimension];
        foreach (float[] vector in vectors)
        {
            for (int index = 0; index < dimension; index++)
            {
                mean[index] += vector[index];
            }
        }

        for (int index = 0; index < dimension; index++)
        {
            mean[index] /= vectors.Count;
        }

        var centered = new float[vectors.Count][];
        double totalVariance = 0;
        for (int row = 0; row < vectors.Count; row++)
        {
            var copy = new float[dimension];
            for (int index = 0; index < dimension; index++)
            {
                copy[index] = (float)(vectors[row][index] - mean[index]);
                totalVariance += copy[index] * copy[index];
            }

            centered[row] = copy;
        }

        if (totalVariance <= 1e-12)
        {
            return CenterOnly(vectors.Count);
        }

        cancellationToken.ThrowIfCancellationRequested();
        float[] first = NormalizeOrFallback(RandomUnit(dimension, Seed));
        if (!PowerIterate(centered, first, null, cancellationToken, out first))
        {
            return CenterOnly(vectors.Count);
        }

        float[] second = NormalizeOrFallback(RandomUnit(dimension, Seed + 1));
        Orthogonalize(second, first);
        if (!TryNormalize(second))
        {
            second = NormalizeOrFallback(RandomUnit(dimension, Seed + 2));
            Orthogonalize(second, first);
            if (!TryNormalize(second))
            {
                return ProjectAlongFirstAxis(centered, first);
            }
        }

        PowerIterate(centered, second, first, cancellationToken, out second);
        double[] rawX = new double[vectors.Count];
        double[] rawY = new double[vectors.Count];
        for (int row = 0; row < vectors.Count; row++)
        {
            rawX[row] = Dot(centered[row], first);
            rawY[row] = Dot(centered[row], second);
        }

        double[] x = NormalizeRange(rawX);
        double[] y = NormalizeRange(rawY);
        var result = new EmbeddingMapCoordinate[vectors.Count];
        for (int row = 0; row < vectors.Count; row++)
        {
            result[row] = new EmbeddingMapCoordinate(row, x[row], y[row]);
        }

        return result;
    }

    private static IReadOnlyList<EmbeddingMapCoordinate> ProjectAlongFirstAxis(float[][] centered, float[] first)
    {
        double[] rawX = centered.Select(row => (double)Dot(row, first)).ToArray();
        double[] x = NormalizeRange(rawX);
        return x.Select((value, index) => new EmbeddingMapCoordinate(index, value, 0.5)).ToArray();
    }

    private static IReadOnlyList<EmbeddingMapCoordinate> CenterOnly(int count) =>
        Enumerable.Range(0, count).Select(index => new EmbeddingMapCoordinate(index, 0.5, 0.5)).ToArray();

    private static bool PowerIterate(
        float[][] centered,
        float[] start,
        float[]? orthogonalTo,
        CancellationToken cancellationToken,
        out float[] result)
    {
        float[] current = start;
        for (int iteration = 0; iteration < MaxIterations; iteration++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            float[] next = MultiplyCovariance(centered, current);
            if (orthogonalTo is not null)
            {
                Orthogonalize(next, orthogonalTo);
            }

            if (!TryNormalize(next))
            {
                result = current;
                return iteration > 0 || orthogonalTo is null;
            }

            current = next;
        }

        result = current;
        return true;
    }

    private static float[] MultiplyCovariance(float[][] centered, float[] vector)
    {
        int dimension = vector.Length;
        var result = new float[dimension];
        var gate = new object();
        Parallel.For(
            0,
            centered.Length,
            () => new float[dimension],
            (row, _, local) =>
            {
                float dot = Dot(centered[row], vector);
                for (int index = 0; index < dimension; index++)
                {
                    local[index] += dot * centered[row][index];
                }

                return local;
            },
            local =>
            {
                lock (gate)
                {
                    for (int index = 0; index < dimension; index++)
                    {
                        result[index] += local[index];
                    }
                }
            });
        return result;
    }

    private static void Orthogonalize(float[] vector, float[] axis)
    {
        double projection = Dot(vector, axis);
        for (int index = 0; index < vector.Length; index++)
        {
            vector[index] -= (float)projection * axis[index];
        }
    }

    private static double[] NormalizeRange(double[] values)
    {
        double minimum = values.Min();
        double maximum = values.Max();
        double range = maximum - minimum;
        if (range <= 1e-12)
        {
            return Enumerable.Repeat(0.5, values.Length).ToArray();
        }

        return values.Select(value => (value - minimum) / range).ToArray();
    }

    private static float[] NormalizeOrFallback(float[] vector)
    {
        if (TryNormalize(vector))
        {
            return vector;
        }

        var fallback = new float[vector.Length];
        fallback[0] = 1;
        return fallback;
    }

    private static bool TryNormalize(float[] vector)
    {
        double sum = 0;
        for (int index = 0; index < vector.Length; index++)
        {
            sum += (double)vector[index] * vector[index];
        }

        if (sum <= 1e-24 || double.IsNaN(sum) || double.IsInfinity(sum))
        {
            return false;
        }

        float scale = (float)(1.0 / Math.Sqrt(sum));
        for (int index = 0; index < vector.Length; index++)
        {
            vector[index] *= scale;
        }

        return true;
    }

    private static float Dot(float[] left, float[] right)
    {
        double sum = 0;
        for (int index = 0; index < left.Length; index++)
        {
            sum += (double)left[index] * right[index];
        }

        return (float)sum;
    }

    private static float[] RandomUnit(int dimension, int seed)
    {
        var vector = new float[dimension];
        uint state = unchecked((uint)seed);
        for (int index = 0; index < dimension; index++)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            vector[index] = (state / (float)uint.MaxValue) * 2f - 1f;
        }

        if (!TryNormalize(vector))
        {
            vector[0] = 1;
        }

        return vector;
    }
}
