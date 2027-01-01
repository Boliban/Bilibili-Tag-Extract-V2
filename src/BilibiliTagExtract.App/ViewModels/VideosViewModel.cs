using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;
using BilibiliTagExtract.App.Services;
using BilibiliTagExtract.Core.Models;
using BilibiliTagExtract.Infrastructure.Import;
using BilibiliTagExtract.Infrastructure.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BilibiliTagExtract.App.ViewModels;

public sealed partial class VideosViewModel(AppServices services) : PageViewModel
{
    public const int PageSize = 24;
    private CancellationTokenSource? _coverCancellation;

    public override string Eyebrow => "LIBRARY";

    public override string Title => "视频库";

    public override string Description => "导入、搜索和浏览视频；可切换大图标卡片与小图标列表，并分页查看封面、标签和分类。";

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial bool HasVideos { get; set; }

    [ObservableProperty]
    public partial string ListSummary { get; set; } = "尚未加载";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCardsView), nameof(IsListView))]
    public partial string ViewMode { get; set; } = "cards";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanGoPrevious), nameof(CanGoNext))]
    public partial int CurrentPage { get; set; } = 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanGoNext))]
    public partial int TotalPages { get; set; } = 1;

    [ObservableProperty]
    public partial string PaginationText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int TotalCount { get; set; }

    [ObservableProperty]
    public partial string EmptyHeading { get; set; } = "视频库为空";

    [ObservableProperty]
    public partial string EmptyDescription { get; set; } =
        "点击“导入 V1 JSON”，选择 V1 输出的 merged_history_with_tags.json。导入器只读取该文件，并写入 V2 自己的 SQLite 数据库。";

    public bool IsEmpty => !HasVideos;

    public bool IsCardsView => ViewMode == "cards";

    public bool IsListView => ViewMode == "list";

    public bool CanGoPrevious => CurrentPage > 1;

    public bool CanGoNext => CurrentPage < TotalPages;

    public ObservableCollection<VideoListItem> Rows { get; } = [];

    public override Task RefreshAsync()
    {
        ViewMode = services.GetVideoLibraryView();
        LoadRows();
        return Task.CompletedTask;
    }

    [RelayCommand]
    private async Task SearchAsync()
    {
        CurrentPage = 1;
        await RefreshAsync();
    }

    [RelayCommand]
    private async Task PreviousPageAsync()
    {
        if (!CanGoPrevious)
        {
            return;
        }

        CurrentPage--;
        await RefreshAsync();
    }

    [RelayCommand]
    private async Task NextPageAsync()
    {
        if (!CanGoNext)
        {
            return;
        }

        CurrentPage++;
        await RefreshAsync();
    }

    [RelayCommand]
    private void ShowCards() => SetViewMode("cards");

    [RelayCommand]
    private void ShowList() => SetViewMode("list");

    public async Task ImportFromFileAsync(string path)
    {
        await RunBusyAsync(async (cancellationToken, progress) =>
        {
            progress.Report("正在解析 V1 合并 JSON…");
            V1ImportResult parsed = await Task.Run(() => V1HistoryImporter.ParseFile(path), cancellationToken);
            if (parsed.Videos.Count == 0)
            {
                throw new InvalidDataException("文件中没有可导入的 archive 视频记录。");
            }

            cancellationToken.ThrowIfCancellationRequested();
            progress.Report($"正在写入 {parsed.Videos.Count} 条视频…");
            VideoImportSummary summary = await Task.Run(
                () => services.Store.ImportVideos(parsed.Videos, Path.GetFileName(path)),
                cancellationToken);
            CurrentPage = 1;
            await RefreshAsync();
            StatusMessage =
                $"导入完成：源记录 {parsed.SourceRecords} 条，有效 {parsed.Videos.Count} 条，新增 {summary.Inserted}，更新 {summary.Updated}，跳过 {parsed.SkippedRecords}。";
        });
    }

    private void SetViewMode(string mode)
    {
        if (ViewMode == mode)
        {
            return;
        }

        ViewMode = mode;
        services.SetVideoLibraryView(mode);
    }

    private void LoadRows()
    {
        int total = services.Store.GetVideoCount(SearchText);
        TotalPages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
        CurrentPage = Math.Clamp(CurrentPage, 1, TotalPages);
        IReadOnlyList<VideoListRow> rows = services.Store.GetVideoRows(
            SearchText,
            PageSize,
            (CurrentPage - 1) * PageSize);

        ClearRows();
        foreach (VideoListRow row in rows)
        {
            Rows.Add(VideoListItem.From(row));
        }

        TotalCount = total;
        HasVideos = Rows.Count > 0;
        string search = SearchText.Trim();
        ListSummary = total == 0
            ? search.Length == 0 ? "视频库为空" : $"“{search}”没有匹配的视频"
            : search.Length == 0
                ? $"按观看时间倒序 · 共 {total} 条"
                : $"“{search}”匹配 {total} 条";
        EmptyHeading = total == 0 && search.Length == 0 ? "视频库为空" : "没有匹配的视频";
        EmptyDescription = total == 0 && search.Length == 0
            ? "点击“导入 V1 JSON”，选择 V1 输出的 merged_history_with_tags.json。导入器只读取该文件，并写入 V2 自己的 SQLite 数据库。"
            : "没有找到符合当前搜索条件的视频。请调整标题、BV 号或分区关键词后重试。";
        PaginationText = $"第 {CurrentPage} / {TotalPages} 页 · 共 {total} 条 · 每页 {PageSize} 条";

        if (Rows.Count > 0)
        {
            _coverCancellation = new CancellationTokenSource();
            _ = LoadCoversAsync(Rows.ToArray(), _coverCancellation.Token);
        }
    }

    private async Task LoadCoversAsync(IReadOnlyList<VideoListItem> items, CancellationToken cancellationToken)
    {
        using var gate = new SemaphoreSlim(4);
        IEnumerable<Task> tasks = items
            .Where(item => !string.IsNullOrWhiteSpace(item.CoverUrl))
            .Select(async item =>
            {
                bool acquired = false;
                try
                {
                    await gate.WaitAsync(cancellationToken);
                    acquired = true;
                    if (cancellationToken.IsCancellationRequested)
                    {
                        return;
                    }

                    BilibiliTagExtract.Infrastructure.Llm.CoverImage? cover =
                        await services.CoverImages.GetAsync(item.CoverUrl, cancellationToken);
                    if (cover is null || cancellationToken.IsCancellationRequested)
                    {
                        return;
                    }

                    var bitmap = new Bitmap(new MemoryStream(cover.JpegBytes));
                    if (cancellationToken.IsCancellationRequested)
                    {
                        bitmap.Dispose();
                        return;
                    }

                    item.SetCover(bitmap);
                }
                catch (OperationCanceledException)
                {
                }
                catch (Exception)
                {
                    // Missing covers are an expected state; the card/list shows a placeholder.
                }
                finally
                {
                    if (acquired)
                    {
                        gate.Release();
                    }
                }
            });
        await Task.WhenAll(tasks);
    }

    private void ClearRows()
    {
        _coverCancellation?.Cancel();
        _coverCancellation?.Dispose();
        _coverCancellation = null;
        foreach (VideoListItem item in Rows)
        {
            item.DisposeCover();
        }

        Rows.Clear();
    }
}

public sealed partial class VideoListItem : ObservableObject
{
    public required string Title { get; init; }

    public required string Bvid { get; init; }

    public required string Partition { get; init; }

    public required string Category { get; init; }

    public required string Source { get; init; }

    public required string WatchedAt { get; init; }

    public required string? CoverUrl { get; init; }

    public required IReadOnlyList<TagChipItem> TagChips { get; init; }

    public required string MoreTagsText { get; init; }

    public bool HasTags => TagChips.Count > 0;

    public bool NoTags => !HasTags;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCover), nameof(NoCover))]
    public partial Bitmap? Cover { get; set; }

    public bool HasCover => Cover is not null;

    public bool NoCover => !HasCover;

    public void SetCover(Bitmap bitmap)
    {
        Bitmap? previous = Cover;
        Cover = bitmap;
        previous?.Dispose();
    }

    public void DisposeCover()
    {
        Bitmap? cover = Cover;
        Cover = null;
        cover?.Dispose();
    }

    public static VideoListItem From(VideoListRow row)
    {
        string watchedAt = row.ViewAt > 0
            ? DateTimeOffset.FromUnixTimeSeconds(row.ViewAt).ToLocalTime().ToString("yyyy-MM-dd")
            : "—";
        IReadOnlyList<string> tags = row.Tags ?? [];
        TagChipItem[] chips = tags
            .Take(3)
            .Select(tag => new TagChipItem { Text = tag })
            .ToArray();
        return new VideoListItem
        {
            Title = row.Title,
            Bvid = row.Bvid,
            Partition = string.IsNullOrWhiteSpace(row.PartitionName) ? "—" : row.PartitionName,
            Category = row.CategoryName ?? "未分类",
            Source = row.Origin?.ToDisplayName() ?? "—",
            WatchedAt = watchedAt,
            CoverUrl = row.CoverUrl,
            TagChips = chips,
            MoreTagsText = tags.Count > 3 ? $"+{tags.Count - 3}" : string.Empty,
        };
    }
}

public sealed class TagChipItem
{
    public required string Text { get; init; }
}
