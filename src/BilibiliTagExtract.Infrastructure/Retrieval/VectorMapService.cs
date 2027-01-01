using BilibiliTagExtract.Core.Embeddings;
using BilibiliTagExtract.Core.Models;
using BilibiliTagExtract.Infrastructure.Storage;

namespace BilibiliTagExtract.Infrastructure.Retrieval;

public sealed record VectorMapPoint(
    long VideoId,
    string Bvid,
    string Title,
    double X,
    double Y,
    string CategoryId,
    string CategoryName,
    string ColorHex);

public sealed record VectorMapResult(
    IReadOnlyList<VectorMapPoint> Points,
    int TotalVectors,
    int SampledVectors);

/// <summary>
/// Builds the data behind the 2D vector map: samples at most maxPoints embeddings
/// deterministically, projects them with PCA, and joins effective labels for colors.
/// </summary>
public sealed class VectorMapService(BilibiliStore store)
{
    public VectorMapResult Build(
        string modelId,
        int maxPoints = 1500,
        CancellationToken cancellationToken = default)
    {
        List<StoredEmbedding> all = store.GetEmbeddings(modelId)
            .OrderBy(embedding => embedding.VideoId)
            .ToList();
        if (all.Count == 0)
        {
            return new VectorMapResult([], 0, 0);
        }

        int dimension = all.GroupBy(embedding => embedding.Vector.Length)
            .OrderByDescending(group => group.Count())
            .First()
            .Key;
        all = all.Where(embedding => embedding.Vector.Length == dimension).ToList();
        int target = Math.Clamp(maxPoints, 1, 5000);
        var sampled = new List<StoredEmbedding>(Math.Min(target, all.Count));
        if (all.Count <= target)
        {
            sampled.AddRange(all);
        }
        else
        {
            for (int index = 0; index < target; index++)
            {
                sampled.Add(all[(int)((long)index * all.Count / target)]);
            }
        }

        IReadOnlyList<EmbeddingMapCoordinate> coordinates = EmbeddingMapProjector.Project(
            sampled.Select(embedding => embedding.Vector).ToArray(),
            cancellationToken);
        var rows = new Dictionary<long, VideoListRow>();
        foreach (long[] chunk in sampled.Select(embedding => embedding.VideoId).Chunk(400))
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (VideoListRow row in store.GetVideoRowsByIds(chunk))
            {
                rows[row.Id] = row;
            }
        }

        IReadOnlyDictionary<long, VideoLabelRow> labels = store.GetLabels();
        Dictionary<string, Core.Categories.CategoryDefinition> categories = store
            .GetCategories(includeArchived: true)
            .ToDictionary(category => category.Id, StringComparer.Ordinal);
        var points = new List<VectorMapPoint>(sampled.Count);
        foreach (EmbeddingMapCoordinate coordinate in coordinates)
        {
            StoredEmbedding embedding = sampled[coordinate.Index];
            if (!rows.TryGetValue(embedding.VideoId, out VideoListRow? row))
            {
                continue;
            }

            string categoryId = string.Empty;
            string categoryName = "未分类";
            string colorHex = "#8C9994";
            if (labels.TryGetValue(embedding.VideoId, out VideoLabelRow? label) &&
                categories.TryGetValue(label.CategoryId, out Core.Categories.CategoryDefinition? category))
            {
                categoryId = category.Id;
                categoryName = category.Name;
                colorHex = category.ColorHex;
            }

            points.Add(new VectorMapPoint(
                embedding.VideoId,
                row.Bvid,
                row.Title,
                coordinate.X,
                coordinate.Y,
                categoryId,
                categoryName,
                colorHex));
        }

        return new VectorMapResult(points, all.Count, sampled.Count);
    }
}
