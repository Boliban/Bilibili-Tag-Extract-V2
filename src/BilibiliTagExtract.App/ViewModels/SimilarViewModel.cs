using System.Collections.ObjectModel;
using BilibiliTagExtract.App.Services;
using BilibiliTagExtract.Core.Models;
using BilibiliTagExtract.Infrastructure.Retrieval;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BilibiliTagExtract.App.ViewModels;

public sealed partial class SimilarViewModel(AppServices services) : PageViewModel
{
    public const int PageSize = 10;
    private const int MaxResults = 100;
    private readonly List<SearchHit> _allHits = [];
    private string? _queryBvid;
    private SearchHit? _topHit;

    public override string Eyebrow => "VECTOR SEARCH";

    public override string Title => "相似视频";

    public override string Description => "输入 BV 号复用已有向量查找相似视频；最多取前 100 条相似结果并分页查看。";

    [ObservableProperty]
    public partial string QueryBvid { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial bool HasResults { get; set; }

    [ObservableProperty]
    public partial bool CanAcceptTop { get; set; }

    [ObservableProperty]
    public partial string ResultsTitle { get; set; } = "还没有检索结果";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanGoPrevious), nameof(CanGoNext))]
    public partial int CurrentPage { get; set; } = 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanGoNext))]
    public partial int TotalPages { get; set; } = 1;

    [ObservableProperty]
    public partial string PaginationText { get; set; } = string.Empty;

    public bool IsEmpty => !HasResults;

    public bool CanGoPrevious => CurrentPage > 1;

    public bool CanGoNext => CurrentPage < TotalPages;

    public ObservableCollection<SimilarHitItem> VisibleHits { get; } = [];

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
                () => services.VectorSearch.Search(QueryBvid, MaxResults, cancellationToken),
                cancellationToken);
            _allHits.Clear();
            _allHits.AddRange(result.Hits);
            _queryBvid = result.Query.Bvid;
            _topHit = _allHits.FirstOrDefault();
            HasResults = _allHits.Count > 0;
            CanAcceptTop = _topHit?.CategoryId is not null;
            CurrentPage = 1;
            TotalPages = Math.Max(1, (int)Math.Ceiling(_allHits.Count / (double)PageSize));
            ApplyPage();
            ResultsTitle = _allHits.Count == 0
                ? $"与 {result.Query.Bvid} 最相似的视频"
                : $"与 {result.Query.Bvid} 最相似的视频（前 {_allHits.Count} 条）";
            StatusMessage = _allHits.Count == 0
                ? "没有其它已向量化的视频可供比较。"
                : $"检索完成：显示前 {_allHits.Count} 条；相似度是归一化向量的余弦相似度。";
        });
    }

    [RelayCommand]
    private void PreviousPage()
    {
        if (!CanGoPrevious)
        {
            return;
        }

        CurrentPage--;
        ApplyPage();
    }

    [RelayCommand]
    private void NextPage()
    {
        if (!CanGoNext)
        {
            return;
        }

        CurrentPage++;
        ApplyPage();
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

    private void ApplyPage()
    {
        VisibleHits.Clear();
        foreach (SearchHit hit in _allHits.Skip((CurrentPage - 1) * PageSize).Take(PageSize))
        {
            VisibleHits.Add(SimilarHitItem.From(hit));
        }

        PaginationText =
            $"第 {CurrentPage} / {TotalPages} 页 · 每页 {PageSize} 条 · 本次检索最多显示前 {MaxResults} 条相似结果";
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
