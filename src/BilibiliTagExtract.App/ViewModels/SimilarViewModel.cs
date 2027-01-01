using System.Collections.ObjectModel;
using BilibiliTagExtract.App.Services;
using BilibiliTagExtract.Core.Models;
using BilibiliTagExtract.Infrastructure.Retrieval;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BilibiliTagExtract.App.ViewModels;

public sealed partial class SimilarViewModel(AppServices services) : PageViewModel
{
    private string? _queryBvid;
    private SearchHit? _topHit;

    public override string Eyebrow => "VECTOR SEARCH";

    public override string Title => "相似视频";

    public override string Description => "输入 BV 号复用已有向量查找相似视频；归属类别取自有效标签，不调用 embedding 或 LLM。";

    [ObservableProperty]
    public partial string QueryBvid { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial bool HasResults { get; set; }

    [ObservableProperty]
    public partial bool CanAcceptTop { get; set; }

    [ObservableProperty]
    public partial string ResultsTitle { get; set; } = "还没有检索结果";

    public bool IsEmpty => !HasResults;

    public ObservableCollection<SimilarHitItem> Hits { get; } = [];

    [RelayCommand]
    private async Task SearchAsync()
    {
        if (string.IsNullOrWhiteSpace(QueryBvid))
        {
            StatusMessage = "请输入要检索的 BV 号。";
            return;
        }

        await RunBusyAsync(async (cancellationToken, progress) =>
        {
            progress.Report("正在比较已保存的向量…");
            SimilarSearchResult result = await Task.Run(
                () => services.VectorSearch.Search(QueryBvid, 10, cancellationToken),
                cancellationToken);
            Hits.Clear();
            foreach (SearchHit hit in result.Hits)
            {
                Hits.Add(SimilarHitItem.From(hit));
            }

            _queryBvid = result.Query.Bvid;
            _topHit = result.Hits.FirstOrDefault();
            HasResults = Hits.Count > 0;
            CanAcceptTop = _topHit?.CategoryId is not null;
            ResultsTitle = $"与 {result.Query.Bvid} 最相似的视频（{Hits.Count} 条）";
            StatusMessage = Hits.Count == 0
                ? "没有其它已向量化的视频可供比较。"
                : "检索完成。相似度是归一化向量的余弦相似度。";
        });
    }

    [RelayCommand]
    private async Task AcceptTopAsync()
    {
        if (_queryBvid is null || _topHit is null)
        {
            StatusMessage = "请先完成一次相似检索。";
            return;
        }

        string categoryName = _topHit.CategoryName ?? "未知";
        await RunBusyAsync(async (cancellationToken, _) =>
        {
            await Task.Run(
                () => services.VectorSearch.AcceptTopNeighbor(_queryBvid, _topHit),
                cancellationToken);
            CanAcceptTop = false;
            StatusMessage = $"已将最相似邻居的类别“{categoryName}”写为 {_queryBvid} 的人工标签。";
        });
    }
}

public sealed class SimilarHitItem
{
    public required string Title { get; init; }

    public required string Bvid { get; init; }

    public required string Similarity { get; init; }

    public required string Category { get; init; }

    public required string Source { get; init; }

    public static SimilarHitItem From(SearchHit hit) =>
        new()
        {
            Title = hit.Title,
            Bvid = hit.Bvid,
            Similarity = hit.Similarity.ToString("0.000"),
            Category = hit.CategoryName ?? "未分类",
            Source = hit.Origin?.ToDisplayName() ?? "—",
        };
}
