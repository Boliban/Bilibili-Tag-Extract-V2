using System.Collections.ObjectModel;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using BilibiliTagExtract.App.Services;
using BilibiliTagExtract.Infrastructure.Retrieval;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BilibiliTagExtract.App.ViewModels;

public sealed partial class VectorMapViewModel(AppServices services) : ObservableObject
{
    [ObservableProperty]
    public partial bool IsMapVisible { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<VectorMapPoint> Points { get; set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial bool HasPoints { get; set; }

    [ObservableProperty]
    public partial string Summary { get; set; } = "尚未加载";

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    public bool IsEmpty => !HasPoints;

    public ObservableCollection<VectorMapLegendItem> Legend { get; } = [];

    public async Task RefreshAsync()
    {
        IsMapVisible = services.IsVectorMapEnabled;
        if (!IsMapVisible)
        {
            Points = [];
            HasPoints = false;
            Legend.Clear();
            Summary = "向量地图已在设置中关闭。";
            return;
        }

        IsLoading = true;
        Summary = "正在计算向量地图（PCA 前两主成分）…";
        try
        {
            string modelId = services.GetActiveEmbeddingModelId();
            int maxPoints = services.GetVectorMapMaxPoints();
            VectorMapResult result = await Task.Run(
                () => services.CreateVectorMapService().Build(modelId, maxPoints));
            Points = result.Points;
            HasPoints = result.Points.Count > 0;
            Legend.Clear();
            foreach (IGrouping<string, VectorMapPoint> group in result.Points.GroupBy(
                         point => point.CategoryName + "\u001f" + point.ColorHex,
                         StringComparer.Ordinal).OrderByDescending(group => group.Count()))
            {
                VectorMapPoint first = group.First();
                Legend.Add(new VectorMapLegendItem
                {
                    Name = first.CategoryName,
                    Brush = new ImmutableSolidColorBrush(Color.Parse(first.ColorHex)),
                    CountText = group.Count().ToString(),
                });
            }

            Summary = result.TotalVectors == 0
                ? "还没有已向量化的视频。先到智能分类运行零样本分类，或导入带向量的数据。"
                : result.SampledVectors < result.TotalVectors
                    ? $"共 {result.TotalVectors} 条向量，下采样显示 {result.SampledVectors} 个点。点颜色表示有效标签的类别。"
                    : $"共 {result.TotalVectors} 条向量，显示全部 {result.SampledVectors} 个点。点颜色表示有效标签的类别。";
        }
        catch (Exception exception)
        {
            Points = [];
            HasPoints = false;
            Legend.Clear();
            Summary = "向量地图计算失败：" + exception.Message;
        }
        finally
        {
            IsLoading = false;
        }
    }
}

public sealed class VectorMapLegendItem
{
    public required string Name { get; init; }

    public required IBrush Brush { get; init; }

    public required string CountText { get; init; }
}
