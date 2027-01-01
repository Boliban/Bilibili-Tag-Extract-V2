using BilibiliTagExtract.Core.Models;
using BilibiliTagExtract.Infrastructure.Storage;
using BilibiliTagExtract.Infrastructure.Training;

namespace BilibiliTagExtract.Tests;

public sealed class TrainingServiceTests
{
    [Fact]
    public void Trains_linear_head_evaluates_and_applies_to_unlabeled_videos()
    {
        using TestDataDirectory directory = new();
        var store = new BilibiliStore(directory.Path);
        store.Initialize();
        const string modelId = "fake-embedding-v1";
        var videos = new List<VideoRecord>();
        for (int index = 0; index < 6; index++)
        {
            videos.Add(new VideoRecord(0, $"BVCAT{index}", $"猫咪 {index}", "喵星人", null, ["猫"], index, null));
            videos.Add(new VideoRecord(0, $"BVCODE{index}", $"编程 {index}", "软件应用", null, ["软件"], index, null));
        }

        videos.Add(new VideoRecord(0, "BVNEWCAT", "新猫视频", "喵星人", null, ["猫"], 99, null));
        videos.Add(new VideoRecord(0, "BVNEWCODE", "新编程视频", "软件应用", null, ["软件"], 100, null));
        store.ImportVideos(videos, "synthetic.json");

        var embeddings = new List<StoredEmbedding>();
        foreach (VideoRecord video in store.GetAllVideosWithTags())
        {
            bool isCat = video.Bvid.Contains("CAT", StringComparison.Ordinal);
            float[] vector = new float[512];
            vector[0] = 1f;
            vector[1] = 0.1f;
            vector[511] = 0.1f;
            if (!isCat)
            {
                vector[0] = 0f;
                vector[1] = 0f;
                vector[256] = 1f;
                vector[257] = 0.1f;
            }
            BilibiliTagExtract.Core.Embeddings.VectorMath.Normalize(vector);
            embeddings.Add(new StoredEmbedding(video.Id, modelId, vector.Length, "hash", vector));
            if (!video.Bvid.StartsWith("BVNEW", StringComparison.Ordinal))
            {
                store.SetManualLabel(video.Id, isCat ? "starter-cats" : "starter-tech");
            }
        }

        store.UpsertEmbeddings(embeddings);
        var service = new TrainingService(store, Path.Combine(directory.Path, "models"));

        TrainingRunResult result = service.Train(modelId, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(12, result.SampleCount);
        Assert.Equal(2, result.CategoryCount);
        Assert.True(result.Accuracy >= 0.5, $"accuracy was {result.Accuracy}");
        Assert.True(result.MacroF1 >= 0.5, $"macro F1 was {result.MacroF1}");
        Assert.True(File.Exists(result.ArtifactPath));
        ModelArtifactRow? active = store.GetActiveModelArtifact();
        Assert.NotNull(active);
        Assert.Equal(result.Version, active.Version);

        ApplyModelResult applied = service.ApplyActiveModel(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(14, applied.VideosProcessed);
        Assert.Equal(2, applied.LabelsWritten);
        VideoRecord newCat = store.GetVideoByBvid("BVNEWCAT")!;
        VideoRecord newCode = store.GetVideoByBvid("BVNEWCODE")!;
        IReadOnlyDictionary<long, VideoLabelRow> labels = store.GetLabels();
        Assert.Equal("starter-cats", labels[newCat.Id].CategoryId);
        Assert.Equal("starter-tech", labels[newCode.Id].CategoryId);
        Assert.Equal(LabelOrigin.Model, labels[newCat.Id].Origin);
        Assert.Equal(LabelOrigin.Model, labels[newCode.Id].Origin);
        VideoRecord trainedCat = store.GetVideoByBvid("BVCAT0")!;
        Assert.Equal(LabelOrigin.Manual, labels[trainedCat.Id].Origin);
    }
}
