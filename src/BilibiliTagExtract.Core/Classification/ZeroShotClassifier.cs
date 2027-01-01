namespace BilibiliTagExtract.Core.Classification;

public static class ZeroShotClassifier
{
    public static IReadOnlyList<CategoryScore> Rank(float[] videoVector, IReadOnlyList<CategoryPrototype> prototypes)
    {
        ArgumentNullException.ThrowIfNull(videoVector);
        ArgumentNullException.ThrowIfNull(prototypes);

        return prototypes
            .Where(prototype => prototype.Vector.Length == videoVector.Length)
            .Select(prototype => new CategoryScore(prototype.Category, Dot(videoVector, prototype.Vector)))
            .OrderByDescending(score => score.Score)
            .ThenBy(score => score.Category.SortOrder)
            .ThenBy(score => score.Category.Id, StringComparer.Ordinal)
            .ToArray();
    }

    private static float Dot(float[] left, float[] right)
    {
        float sum = 0;
        for (int index = 0; index < left.Length; index++)
        {
            sum += left[index] * right[index];
        }

        return sum;
    }
}
