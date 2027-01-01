using BilibiliTagExtract.Core.Classification;
using BilibiliTagExtract.Core.Embeddings;
using BilibiliTagExtract.Core.Models;
using BilibiliTagExtract.Infrastructure.Storage;

namespace BilibiliTagExtract.Infrastructure.Classification;

public sealed record ZeroShotRunResult(int VideosProcessed, int NewEmbeddings, int ReusedEmbeddings, int LabelsWritten);

/// <summary>
/// Embeds titles/partitions/tags, builds category prototypes from names and descriptions,
/// and stores top-1 zero-shot labels without overwriting manual or LLM labels.
/// </summary>
public sealed class ZeroShotService(BilibiliStore store, IEmbeddingService embedding)
{
    public ZeroShotRunResult Run(IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<Core.Categories.CategoryDefinition> categories = store.GetCategories();
        if (categories.Count == 0)
        {
            throw new InvalidOperationException("请先建立至少一个类别。");
        }

        IReadOnlyList<VideoRecord> videos = store.GetAllVideosWithTags();
        if (videos.Count == 0)
        {
            throw new InvalidOperationException("视频库为空，请先导入 V1 合并 JSON。");
        }

        cancellationToken.ThrowIfCancellationRequested();
        progress?.Report($"正在加载 {categories.Count} 个类别原型…");
        float[][] prototypeVectors = embedding.Embed(
            categories.Select(EmbeddingTextBuilder.BuildCategoryText).ToArray(),
            cancellationToken);
        IReadOnlyList<CategoryPrototype> prototypes = categories
            .Select((category, index) => new CategoryPrototype(category, prototypeVectors[index]))
            .ToArray();

        Dictionary<long, StoredEmbedding> cached = store.GetEmbeddings(embedding.ModelId)
            .Where(item => item.Dimension == embedding.Dimension && item.Vector.Length == embedding.Dimension)
            .ToDictionary(item => item.VideoId);
        var vectors = new Dictionary<long, float[]>(videos.Count);
        var pending = new List<PendingVideo>();
        int reused = 0;
        foreach (VideoRecord video in videos)
        {
            string text = EmbeddingTextBuilder.BuildVideoText(video);
            string hash = EmbeddingTextBuilder.VideoTextHash(text);
            if (cached.TryGetValue(video.Id, out StoredEmbedding? existing) &&
                existing.TextHash == hash &&
                existing.Vector.Length == embedding.Dimension)
            {
                vectors[video.Id] = existing.Vector;
                reused++;
            }
            else
            {
                pending.Add(new PendingVideo(video, text, hash));
            }
        }

        int created = 0;
        for (int offset = 0; offset < pending.Count; offset += 64)
        {
            cancellationToken.ThrowIfCancellationRequested();
            List<PendingVideo> chunk = pending.Skip(offset).Take(64).ToList();
            progress?.Report($"正在生成向量 {Math.Min(offset + chunk.Count, pending.Count)}/{pending.Count}…");
            float[][] embeddings = embedding.Embed(chunk.Select(item => item.Text).ToArray(), cancellationToken);
            var stored = new List<StoredEmbedding>(chunk.Count);
            for (int index = 0; index < chunk.Count; index++)
            {
                float[] vector = embeddings[index];
                vectors[chunk[index].Video.Id] = vector;
                stored.Add(new StoredEmbedding(
                    chunk[index].Video.Id,
                    embedding.ModelId,
                    vector.Length,
                    chunk[index].Hash,
                    vector));
            }

            store.UpsertEmbeddings(stored);
            created += stored.Count;
        }

        int labelsWritten = 0;
        for (int index = 0; index < videos.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            VideoRecord video = videos[index];
            IReadOnlyList<CategoryScore> scores = ZeroShotClassifier.Rank(vectors[video.Id], prototypes);
            if (scores.Count == 0)
            {
                continue;
            }

            labelsWritten += store.SetAutomaticLabel(
                video.Id,
                scores[0].Category.Id,
                LabelOrigin.ZeroShot,
                scores[0].Score,
                sourceRef: "zero-shot:" + embedding.ModelId);
            if ((index + 1) % 1000 == 0)
            {
                progress?.Report($"正在写入零样本标签 {index + 1}/{videos.Count}…");
            }
        }

        progress?.Report("零样本分类完成。");
        return new ZeroShotRunResult(videos.Count, created, reused, labelsWritten);
    }

    private sealed record PendingVideo(VideoRecord Video, string Text, string Hash);
}
