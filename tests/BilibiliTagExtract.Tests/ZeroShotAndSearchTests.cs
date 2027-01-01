using BilibiliTagExtract.Core.Embeddings;
using BilibiliTagExtract.Core.Models;
using BilibiliTagExtract.Infrastructure.Classification;
using BilibiliTagExtract.Infrastructure.Retrieval;
using BilibiliTagExtract.Infrastructure.Storage;

namespace BilibiliTagExtract.Tests;

public sealed class ZeroShotAndSearchTests
{
    [Fact]
    public void Zero_shot_embeds_once_and_respects_manual_labels()
    {
        using TestDataDirectory directory = new();
        var store = new BilibiliStore(directory.Path);
        store.Initialize();
        store.ImportVideos(
        [
            new VideoRecord(0, "BVCAT", "猫咪日常", "喵星人", null, ["猫"], 1788226060, null),
            new VideoRecord(0, "BVCODE", "编程教程", "软件应用", null, ["编程"], 1788226061, null),
        ], "synthetic.json");
        var service = new ZeroShotService(store, new FakeEmbeddingService());

        ZeroShotRunResult first = service.Run(cancellationToken: TestContext.Current.CancellationToken);
        ZeroShotRunResult second = service.Run(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(2, first.NewEmbeddings);
        Assert.Equal(0, second.NewEmbeddings);
        Assert.Equal(2, second.ReusedEmbeddings);
        IReadOnlyDictionary<long, VideoLabelRow> labels = store.GetLabels();
        VideoRecord cat = store.GetVideoByBvid("BVCAT")!;
        VideoRecord code = store.GetVideoByBvid("BVCODE")!;
        Assert.Equal("starter-cats", labels[cat.Id].CategoryId);
        Assert.Equal("starter-tech", labels[code.Id].CategoryId);
        Assert.Equal(LabelOrigin.ZeroShot, labels[cat.Id].Origin);

        store.SetManualLabel(cat.Id, "starter-tech");
        service.Run(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(LabelOrigin.Manual, store.GetLabels()[cat.Id].Origin);
        Assert.Equal("starter-tech", store.GetLabels()[cat.Id].CategoryId);
    }

    [Fact]
    public void Similar_search_excludes_self_and_can_accept_top_neighbor()
    {
        using TestDataDirectory directory = new();
        var store = new BilibiliStore(directory.Path);
        store.Initialize();
        store.ImportVideos(
        [
            new VideoRecord(0, "BVCAT", "猫咪日常", "喵星人", null, ["猫"], 1788226060, null),
            new VideoRecord(0, "BVCODE", "编程教程", "软件应用", null, ["编程"], 1788226061, null),
        ], "synthetic.json");
        new ZeroShotService(store, new FakeEmbeddingService()).Run(cancellationToken: TestContext.Current.CancellationToken);
        var search = new VectorSearchService(store);

        SimilarSearchResult result = search.Search("BVCAT", topK: 5, cancellationToken: TestContext.Current.CancellationToken);

        SearchHit hit = Assert.Single(result.Hits);
        Assert.Equal("BVCODE", hit.Bvid);
        Assert.Equal("科技", hit.CategoryName);
        search.AcceptTopNeighbor("BVCAT", hit);
        VideoLabelRow label = store.GetLabels()[result.Query.Id];
        Assert.Equal(LabelOrigin.Manual, label.Origin);
        Assert.Equal("starter-tech", label.CategoryId);
        Assert.Equal("similarity:" + hit.VideoId, label.SourceRef);
    }

    private sealed class FakeEmbeddingService : IEmbeddingService
    {
        public string ModelId => "fake-v1";

        public int Dimension => 4;

        public float[][] Embed(IReadOnlyList<string> texts, CancellationToken cancellationToken = default)
        {
            return texts.Select(text =>
            {
                float[] vector = new float[4];
                if (text.Contains("猫", StringComparison.Ordinal)) vector[0] = 1;
                if (text.Contains("编程", StringComparison.Ordinal) ||
                    text.Contains("软件", StringComparison.Ordinal) ||
                    text.Contains("数码", StringComparison.Ordinal)) vector[1] = 1;
                if (vector.All(value => value == 0)) vector[3] = 1;
                VectorMath.Normalize(vector);
                return vector;
            }).ToArray();
        }
    }
}
