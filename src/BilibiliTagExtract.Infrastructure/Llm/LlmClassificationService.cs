using BilibiliTagExtract.Core.Embeddings;
using BilibiliTagExtract.Core.Llm;
using BilibiliTagExtract.Core.Models;
using BilibiliTagExtract.Infrastructure.Storage;

namespace BilibiliTagExtract.Infrastructure.Llm;

public sealed record LlmRunResult(
    int Considered,
    int CacheHits,
    int ApiVideos,
    int ApiRequests,
    int LabelsWritten,
    int Failed,
    int CoversUsed,
    IReadOnlyList<string> Errors);

/// <summary>
/// v3-vision batch orchestration: download/encode covers, reuse content-addressed cache,
/// call the multimodal client, validate the V3 array response, and persist labels.
/// </summary>
public sealed class LlmClassificationService(
    BilibiliStore store,
    ILlmClient client,
    ICoverImageProvider coverProvider,
    LlmRunOptions options)
{
    public async Task<LlmRunResult> RunAsync(
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(options.ApiKey))
        {
            throw new InvalidOperationException(
                "缺少 LLM API Key。请设置环境变量 DEEPSEEK_API_KEY，或在设置页填写仅本次运行有效的会话密钥。");
        }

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

        var nameToId = categories.ToDictionary(category => category.Name, category => category.Id, StringComparer.Ordinal);
        if (!nameToId.ContainsKey(V3VisionPrompt.FallbackCategoryName))
        {
            nameToId[V3VisionPrompt.FallbackCategoryName] = "system-other";
        }

        var categoryNames = nameToId.Keys.ToArray();
        string systemPrompt = V3VisionPrompt.BuildSystemPrompt(categoryNames, options.ExtraPrompt);
        string promptHash = EmbeddingTextBuilder.ComputeSha256(systemPrompt);
        IReadOnlyDictionary<long, VideoLabelRow> labels = store.GetLabels();
        var pending = new List<PendingItem>();
        int cacheHits = 0;
        int labelsWritten = 0;
        int failed = 0;
        int coversUsed = 0;
        int apiRequests = 0;
        int apiVideos = 0;
        var errors = new List<string>();
        int considered = 0;

        foreach (VideoRecord video in videos)
        {
            if (labels.TryGetValue(video.Id, out VideoLabelRow? existing) && existing.Origin == LabelOrigin.Manual)
            {
                continue;
            }

            considered++;
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report($"正在准备 {video.Bvid} 的封面与缓存键…");
            CoverImage? cover = null;
            if (!string.IsNullOrWhiteSpace(video.CoverUrl))
            {
                cover = await coverProvider.GetAsync(video.CoverUrl, cancellationToken).ConfigureAwait(false);
            }

            bool coverProvided = cover is not null;
            string canonicalText = V3VisionPrompt.BuildItemText(0, video, coverProvided);
            string cacheKey = V3VisionPrompt.BuildCacheKey(
                options.Model,
                promptHash,
                canonicalText,
                cover?.Sha256 ?? "none",
                coverProvided);
            string? cachedCategoryId = store.GetLlmCacheEntry(cacheKey);
            if (cachedCategoryId is not null && nameToId.Values.Contains(cachedCategoryId, StringComparer.Ordinal))
            {
                labelsWritten += store.SetLlmLabel(video.Id, cachedCategoryId, $"llm-cache:{options.Model}:{promptHash[..8]}");
                cacheHits++;
                continue;
            }

            pending.Add(new PendingItem(video, cover, coverProvided, cover?.Sha256 ?? "none", cacheKey));
        }

        int batchSize = Math.Clamp(options.BatchSize, 1, 20);
        int batchCount = 0;
        for (int offset = 0; offset < pending.Count; offset += batchSize)
        {
            cancellationToken.ThrowIfCancellationRequested();
            List<PendingItem> batch = pending.Skip(offset).Take(batchSize).ToList();
            await ProcessBatchAsync(batch).ConfigureAwait(false);
        }

        progress?.Report("LLM 标注完成。");
        return new LlmRunResult(
            considered,
            cacheHits,
            apiVideos,
            apiRequests,
            labelsWritten,
            failed,
            coversUsed,
            errors);

        async Task ProcessBatchAsync(IReadOnlyList<PendingItem> batch)
        {
            cancellationToken.ThrowIfCancellationRequested();
            batchCount++;
            apiRequests++;
            progress?.Report($"正在调用 LLM：第 {batchCount} 批，{batch.Count} 条（已缓存 {cacheHits} 条）…");
            try
            {
                var parts = new List<LlmUserPart>
                {
                    LlmUserPart.TextPart("以下是待分类数据。每条的文本块后紧跟该条封面（若提供）；图片与条目序号一一对应。"),
                };
                for (int index = 0; index < batch.Count; index++)
                {
                    PendingItem item = batch[index];
                    parts.Add(LlmUserPart.TextPart(
                        V3VisionPrompt.BuildItemText(index + 1, item.Video, item.CoverProvided)));
                    if (item.Cover is not null)
                    {
                        parts.Add(LlmUserPart.ImagePart(item.Cover.DataUrl));
                        coversUsed++;
                    }
                }

                string content = await client.CompleteAsync(
                    new LlmRequest(options.BaseUrl, options.Model, options.ApiKey, systemPrompt, parts),
                    cancellationToken).ConfigureAwait(false);
                LlmParseResult parsed = V3VisionPrompt.ParseResults(content, batch.Count, categoryNames);
                if (!parsed.Success)
                {
                    throw new InvalidOperationException(parsed.Error ?? "LLM 响应解析失败。");
                }

                for (int index = 0; index < batch.Count; index++)
                {
                    PendingItem item = batch[index];
                    string categoryName = parsed.Results[index + 1];
                    string categoryId = nameToId[categoryName];
                    labelsWritten += store.SetLlmLabel(
                        item.Video.Id,
                        categoryId,
                        $"llm:{options.Model}:{V3VisionPrompt.Version}:{promptHash[..8]}");
                    store.UpsertLlmCache(item.CacheKey, item.Video.Id, categoryId, options.Model, promptHash);
                    apiVideos++;
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                if (batch.Count > 1)
                {
                    int half = batch.Count / 2;
                    await ProcessBatchAsync(batch.Take(half).ToArray()).ConfigureAwait(false);
                    await ProcessBatchAsync(batch.Skip(half).ToArray()).ConfigureAwait(false);
                    return;
                }

                failed++;
                if (errors.Count < 20)
                {
                    errors.Add($"{batch[0].Video.Bvid}: {exception.Message}");
                }
            }
        }
    }

    private sealed record PendingItem(VideoRecord Video, CoverImage? Cover, bool CoverProvided, string CoverHash, string CacheKey);
}
