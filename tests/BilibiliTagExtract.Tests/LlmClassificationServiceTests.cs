using System.Text.Json;
using BilibiliTagExtract.Core.Models;
using BilibiliTagExtract.Infrastructure.Llm;
using BilibiliTagExtract.Infrastructure.Storage;

namespace BilibiliTagExtract.Tests;

public sealed class LlmClassificationServiceTests
{
    [Fact]
    public async Task Batch_run_writes_llm_labels_and_reuses_cache()
    {
        using TestDataDirectory directory = new();
        var store = new BilibiliStore(directory.Path);
        store.Initialize();
        store.ImportVideos(
        [
            new VideoRecord(0, "BVCAT", "猫咪日常", "喵星人", "https://example.test/cat.jpg", ["猫"], 1, null),
            new VideoRecord(0, "BVCODE", "编程教程", "软件应用", "https://example.test/code.jpg", ["软件"], 2, null),
        ], "synthetic.json");
        var client = new FakeLlmClient();
        var provider = new FakeCoverProvider();
        var service = CreateService(store, client, provider, batchSize: 2);

        LlmRunResult first = await service.RunAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, client.Calls);
        Assert.Equal(2, first.LabelsWritten);
        Assert.Equal(2, first.CoversUsed);
        Assert.Equal(0, first.Failed);
        IReadOnlyDictionary<long, VideoLabelRow> labels = store.GetLabels();
        VideoRecord cat = store.GetVideoByBvid("BVCAT")!;
        VideoRecord code = store.GetVideoByBvid("BVCODE")!;
        Assert.Equal("starter-cats", labels[cat.Id].CategoryId);
        Assert.Equal("starter-tech", labels[code.Id].CategoryId);
        Assert.Equal(LabelOrigin.Llm, labels[cat.Id].Origin);

        store.SetManualLabel(cat.Id, "starter-tech");
        LlmRunResult second = await service.RunAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(1, second.CacheHits);
        Assert.Equal(1, client.Calls);
        Assert.Equal(LabelOrigin.Manual, store.GetLabels()[cat.Id].Origin);
        Assert.Equal("starter-tech", store.GetLabels()[cat.Id].CategoryId);
    }

    [Fact]
    public async Task Invalid_multi_item_response_is_split_and_retried()
    {
        using TestDataDirectory directory = new();
        var store = new BilibiliStore(directory.Path);
        store.Initialize();
        store.ImportVideos(
        [
            new VideoRecord(0, "BVCAT", "猫咪日常", "喵星人", null, ["猫"], 1, null),
            new VideoRecord(0, "BVCODE", "编程教程", "软件应用", null, ["软件"], 2, null),
        ], "synthetic.json");
        var client = new RejectingBatchClient();
        var service = CreateService(store, client, new FakeCoverProvider(), batchSize: 2);

        LlmRunResult result = await service.RunAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(3, client.Calls);
        Assert.Equal(2, result.ApiVideos);
        Assert.Equal(0, result.Failed);
        Assert.Equal(2, store.GetLabels().Count);
    }

    private static LlmClassificationService CreateService(
        BilibiliStore store,
        ILlmClient client,
        ICoverImageProvider provider,
        int batchSize) =>
        new(
            store,
            client,
            provider,
            new LlmRunOptions("https://example.test", "fake-model", "test-key", batchSize, string.Empty));

    private sealed class FakeCoverProvider : ICoverImageProvider
    {
        public Task<CoverImage?> GetAsync(string? coverUrl, CancellationToken cancellationToken = default) =>
            Task.FromResult<CoverImage?>(new CoverImage([1, 2, 3], "cover-hash", "data:image/jpeg;base64,AQID"));
    }

    private sealed class FakeLlmClient : ILlmClient
    {
        public int Calls { get; private set; }

        public Task<string> CompleteAsync(LlmRequest request, CancellationToken cancellationToken = default)
        {
            Calls++;
            Assert.Contains(request.UserParts, part => part.IsImage);
            return Task.FromResult(CategoryJson(request, itemIndex =>
                request.UserParts.Any(part => part.Text.Contains("猫咪日常", StringComparison.Ordinal)) &&
                itemIndex == 1
                    ? "猫咪"
                    : "科技"));
        }

        private static string CategoryJson(LlmRequest request, Func<int, string>? categoryForIndex = null)
        {
            int count = request.UserParts.Count(part => !part.IsImage && part.Text.Length > 0 && char.IsDigit(part.Text[0]));
            var results = Enumerable.Range(1, count)
                .Select(index => new { i = index, c = categoryForIndex?.Invoke(index) ?? "科技" })
                .ToArray();
            return JsonSerializer.Serialize(new { results });
        }
    }

    private sealed class RejectingBatchClient : ILlmClient
    {
        public int Calls { get; private set; }

        public Task<string> CompleteAsync(LlmRequest request, CancellationToken cancellationToken = default)
        {
            Calls++;
            var items = request.UserParts.Where(part => !part.IsImage && part.Text.Length > 0 && char.IsDigit(part.Text[0])).ToList();
            if (items.Count > 1)
            {
                return Task.FromResult("{\"results\":[{\"i\":1,\"c\":\"科技\"}]}");
            }

            string text = items.Single().Text;
            string category = text.Contains("猫咪日常", StringComparison.Ordinal) ? "猫咪" : "科技";
            return Task.FromResult(JsonSerializer.Serialize(new { results = new[] { new { i = 1, c = category } } }));
        }
    }
}
