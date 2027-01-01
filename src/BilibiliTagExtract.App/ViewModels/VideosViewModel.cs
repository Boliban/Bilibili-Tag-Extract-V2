using System.Collections.ObjectModel;
using BilibiliTagExtract.App.Services;
using BilibiliTagExtract.Core.Models;
using BilibiliTagExtract.Infrastructure.Import;
using BilibiliTagExtract.Infrastructure.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BilibiliTagExtract.App.ViewModels;

public sealed partial class VideosViewModel(AppServices services) : PageViewModel
{
    public override string Eyebrow => "LIBRARY";

    public override string Title => "视频库";

    public override string Description => "导入、搜索和查看视频记录。导入只读取 V1 合并 JSON，不改动源文件。";

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial bool HasVideos { get; set; }

    [ObservableProperty]
    public partial string ListSummary { get; set; } = "尚未加载";

    public bool IsEmpty => !HasVideos;

    public ObservableCollection<VideoListItem> Rows { get; } = [];

    public override Task RefreshAsync()
    {
        LoadRows();
        return Task.CompletedTask;
    }

    [RelayCommand]
    private async Task SearchAsync()
    {
        await RefreshAsync();
    }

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
            await RefreshAsync();
            StatusMessage =
                $"导入完成：源记录 {parsed.SourceRecords} 条，有效 {parsed.Videos.Count} 条，新增 {summary.Inserted}，更新 {summary.Updated}，跳过 {parsed.SkippedRecords}。";
        });
    }

    private void LoadRows()
    {
        IReadOnlyList<VideoListRow> rows = services.Store.GetVideoRows(SearchText, 200);
        Rows.Clear();
        foreach (VideoListRow row in rows)
        {
            Rows.Add(VideoListItem.From(row));
        }

        HasVideos = Rows.Count > 0;
        if (string.IsNullOrWhiteSpace(SearchText))
        {
            ListSummary = $"{Rows.Count} 条（按观看时间排序，最多显示 200 条）";
        }
        else
        {
            ListSummary = $"“{SearchText.Trim()}”匹配 {Rows.Count} 条（最多显示 200 条）";
        }
    }
}

public sealed class VideoListItem
{
    public required string Title { get; init; }

    public required string Bvid { get; init; }

    public required string Partition { get; init; }

    public required string Category { get; init; }

    public required string Source { get; init; }

    public required string WatchedAt { get; init; }

    public static VideoListItem From(VideoListRow row)
    {
        string watchedAt = row.ViewAt > 0
            ? DateTimeOffset.FromUnixTimeSeconds(row.ViewAt).ToLocalTime().ToString("yyyy-MM-dd")
            : "—";
        return new VideoListItem
        {
            Title = row.Title,
            Bvid = row.Bvid,
            Partition = string.IsNullOrWhiteSpace(row.PartitionName) ? "—" : row.PartitionName,
            Category = row.CategoryName ?? "未分类",
            Source = row.Origin?.ToDisplayName() ?? "—",
            WatchedAt = watchedAt,
        };
    }
}
