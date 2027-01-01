using BilibiliTagExtract.Core.Models;
using BilibiliTagExtract.Infrastructure.Storage;

namespace BilibiliTagExtract.Tests;

public sealed class BilibiliStoreTests
{
    [Fact]
    public void Initializes_starter_categories_and_imports_videos()
    {
        using TestDataDirectory directory = new();
        var store = new BilibiliStore(directory.Path);
        store.Initialize();
        store.Initialize();

        Assert.Equal(12, store.GetCategories().Count);
        Assert.Contains(store.GetCategories(), category => category.IsSystem && category.Name == "其他");

        VideoImportSummary summary = store.ImportVideos(
        [
            new VideoRecord(0, "BV1", "猫咪", "喵星人", "http://example.test/a.jpg", ["猫", "日常"], 10, "UP"),
            new VideoRecord(0, "BV2", "编程", "软件应用", null, ["软件"], 20, null),
        ], "synthetic.json");

        Assert.Equal(2, summary.Inserted);
        Assert.Equal(0, summary.Updated);
        Assert.Equal(2, store.GetVideoRows().Count);
        Assert.Equal("猫", store.GetVideoByBvid("BV1")!.Tags[0]);
        Assert.Equal("BV1", store.GetVideoRows("猫").Single().Bvid);

        store.ImportVideos([new VideoRecord(0, "BV1", "更新", "喵星人", null, [], 30, null)], "again.json");
        Assert.Equal(2, store.GetVideoRows().Count);
        Assert.Equal("更新", store.GetVideoByBvid("BV1")!.Title);
    }

    [Fact]
    public void Category_rules_protect_the_system_fallback()
    {
        using TestDataDirectory directory = new();
        var store = new BilibiliStore(directory.Path);
        store.Initialize();

        var added = store.AddCategory("摄影", "摄影相关", "#112233");
        Assert.False(added.IsSystem);
        Assert.Throws<InvalidOperationException>(() => store.AddCategory("摄影", "重复", "#112233"));
        Assert.Throws<InvalidOperationException>(() => store.AddCategory("坏名字、", "x", "#112233"));
        Assert.Throws<InvalidOperationException>(() => store.ArchiveCategory("system-other"));

        store.UpdateCategory(added with { Description = "更新后的描述" });
        Assert.Equal("更新后的描述", store.GetCategories().Single(category => category.Id == added.Id).Description);
        store.ArchiveCategory(added.Id);
        Assert.DoesNotContain(store.GetCategories(), category => category.Id == added.Id);
        Assert.Contains(store.GetCategories(includeArchived: true), category => category.Id == added.Id);
    }

    [Fact]
    public void Stats_include_category_origin_and_month_distributions()
    {
        using TestDataDirectory directory = new();
        var store = new BilibiliStore(directory.Path);
        store.Initialize();
        store.ImportVideos(
        [
            new VideoRecord(0, "BV1", "猫咪", "喵星人", null, [], 1788226060, null),
            new VideoRecord(0, "BV2", "编程", "软件应用", null, [], 1788226060, null),
        ], "synthetic.json");
        long first = store.GetVideoByBvid("BV1")!.Id;
        store.SetManualLabel(first, "starter-cats", 0.9);
        store.SetManualLabel(first, "starter-tech", 0.2);

        LibraryStats stats = store.GetStats("test-model");

        Assert.Equal(2, stats.VideoCount);
        Assert.Equal(1, stats.LabeledCount);
        Assert.Equal(12, stats.CategoryCount);
        Assert.Equal("科技", Assert.Single(stats.Categories, item => item.Count == 1).Name);
        Assert.Equal("人工", Assert.Single(stats.Origins).Name);
        Assert.Single(stats.Months);
    }
}
