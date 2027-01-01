using BilibiliTagExtract.Core.Models;
using BilibiliTagExtract.Infrastructure.Retrieval;
using BilibiliTagExtract.Infrastructure.Storage;

namespace BilibiliTagExtract.Tests;

public sealed class VectorMapAndPaginationTests
{
    [Fact]
    public void Video_map_joins_labels_colors_and_samples_at_most_requested_points()
    {
        using TestDataDirectory directory = new();
        var store = new BilibiliStore(directory.Path);
        store.Initialize();
        store.ImportVideos(
        [
            new VideoRecord(0, "BVMAP1", "猫咪", "喵星人", "https://example.test/1.jpg", ["猫"], 30, null),
            new VideoRecord(0, "BVMAP2", "编程", "软件应用", null, ["软件"], 20, null),
            new VideoRecord(0, "BVMAP3", "未标注", "日常", null, [], 10, null),
        ], "synthetic.json");
        VideoRecord first = store.GetVideoByBvid("BVMAP1")!;
        VideoRecord second = store.GetVideoByBvid("BVMAP2")!;
        store.SetManualLabel(first.Id, "starter-cats");
        store.SetManualLabel(second.Id, "starter-tech");
        store.UpsertEmbeddings(
        [
            new StoredEmbedding(first.Id, "map-model", 3, "h1", [1f, 0f, 0f]),
            new StoredEmbedding(second.Id, "map-model", 3, "h2", [0f, 1f, 0f]),
            new StoredEmbedding(store.GetVideoByBvid("BVMAP3")!.Id, "map-model", 3, "h3", [0f, 0f, 1f]),
        ]);
        var service = new VectorMapService(store);

        VectorMapResult all = service.Build("map-model", 100, TestContext.Current.CancellationToken);
        VectorMapResult sampled = service.Build("map-model", 2, TestContext.Current.CancellationToken);

        Assert.Equal(3, all.TotalVectors);
        Assert.Equal(3, all.SampledVectors);
        Assert.Equal(3, all.Points.Count);
        Assert.Contains(all.Points, point => point.Bvid == "BVMAP1" && point.CategoryName == "猫咪" && point.ColorHex == "#D98A3F");
        Assert.Contains(all.Points, point => point.Bvid == "BVMAP3" && point.CategoryName == "未分类");
        Assert.Equal(2, sampled.Points.Count);
        Assert.Equal(3, sampled.TotalVectors);
    }

    [Fact]
    public void Video_queries_are_paginated_and_include_cover_and_ordered_tags()
    {
        using TestDataDirectory directory = new();
        var store = new BilibiliStore(directory.Path);
        store.Initialize();
        store.ImportVideos(
        [
            new VideoRecord(0, "BVPAGE1", "第一个", "科技", "https://example.test/1.jpg", ["标签1", "标签2", "标签3", "标签4"], 30, null),
            new VideoRecord(0, "BVPAGE2", "第二个", "生活", null, [], 20, null),
            new VideoRecord(0, "BVPAGE3", "第三个", "游戏", null, ["游戏"], 10, null),
        ], "synthetic.json");

        IReadOnlyList<VideoListRow> page1 = store.GetVideoRows(limit: 2, offset: 0);
        IReadOnlyList<VideoListRow> page2 = store.GetVideoRows(limit: 2, offset: 2);
        IReadOnlyList<VideoListRow> searched = store.GetVideoRows("第二", limit: 24);

        Assert.Equal(3, store.GetVideoCount());
        Assert.Equal(1, store.GetVideoCount("第二"));
        Assert.Equal(["BVPAGE1", "BVPAGE2"], page1.Select(row => row.Bvid));
        Assert.Single(page2);
        Assert.Equal("BVPAGE3", page2[0].Bvid);
        Assert.Equal("https://example.test/1.jpg", page1[0].CoverUrl);
        Assert.Equal(["标签1", "标签2", "标签3", "标签4"], page1[0].Tags);
        Assert.Equal("BVPAGE2", Assert.Single(searched).Bvid);
    }
}
