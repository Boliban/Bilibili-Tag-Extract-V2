using BilibiliTagExtract.Core.Embeddings;
using BilibiliTagExtract.Core.Models;
using BilibiliTagExtract.Infrastructure.Storage;

namespace BilibiliTagExtract.Infrastructure.Retrieval;

public sealed record SearchHit(
    long VideoId,
    string Bvid,
    string Title,
    string? CategoryId,
    string? CategoryName,
    LabelOrigin? Origin,
    float Similarity);

public sealed record SimilarSearchResult(VideoRecord Query, IReadOnlyList<SearchHit> Hits);

public sealed class VectorSearchService(BilibiliStore store)
{
    public SimilarSearchResult Search(string bvid, int topK = 10, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(bvid))
        {
            throw new InvalidOperationException("请输入 BV 号。");
        }

        VideoRecord query = store.GetVideoByBvid(bvid.Trim())
            ?? throw new InvalidOperationException($"视频库中没有找到 {bvid.Trim()}。");
        IReadOnlyList<StoredEmbedding> ownEmbeddings = store.GetEmbeddingsForVideo(query.Id);
        if (ownEmbeddings.Count == 0)
        {
            throw new InvalidOperationException("这个视频还没有向量，请先运行零样本分类或生成 embedding。");
        }

        StoredEmbedding own = ownEmbeddings[0];
        IReadOnlyList<EmbeddingVector> candidates = store.GetEmbeddings(own.ModelId)
            .Select(item => new EmbeddingVector(item.VideoId, item.Vector))
            .ToArray();
        IReadOnlyList<VectorNeighbor> neighbors = VectorMath.TopK(
            candidates,
            own.Vector,
            Math.Clamp(topK, 1, 100),
            excludeVideoId: query.Id);
        IReadOnlyDictionary<long, VideoListRow> rows = store
            .GetVideoRowsByIds(neighbors.Select(neighbor => neighbor.VideoId).ToArray())
            .ToDictionary(row => row.Id);

        var hits = new List<SearchHit>(neighbors.Count);
        foreach (VectorNeighbor neighbor in neighbors)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!rows.TryGetValue(neighbor.VideoId, out VideoListRow? row))
            {
                continue;
            }

            hits.Add(new SearchHit(
                row.Id,
                row.Bvid,
                row.Title,
                row.CategoryId,
                row.CategoryName,
                row.Origin,
                neighbor.Similarity));
        }

        return new SimilarSearchResult(query, hits);
    }

    public void AcceptTopNeighbor(string queryBvid, SearchHit neighbor)
    {
        ArgumentNullException.ThrowIfNull(neighbor);
        if (string.IsNullOrWhiteSpace(neighbor.CategoryId) || string.IsNullOrWhiteSpace(neighbor.CategoryName))
        {
            throw new InvalidOperationException("最相似的邻居还没有类别，无法据此归类。");
        }

        VideoRecord query = store.GetVideoByBvid(queryBvid.Trim())
            ?? throw new InvalidOperationException("查询视频不存在。");
        if (query.Id == neighbor.VideoId)
        {
            throw new InvalidOperationException("不能采用查询视频自身的标签。");
        }

        store.SetManualLabel(query.Id, neighbor.CategoryId, neighbor.Similarity, $"similarity:{neighbor.VideoId}");
    }
}
