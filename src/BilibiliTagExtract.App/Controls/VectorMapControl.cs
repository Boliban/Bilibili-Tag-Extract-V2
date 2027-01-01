using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using BilibiliTagExtract.Infrastructure.Retrieval;

namespace BilibiliTagExtract.App.Controls;

/// <summary>
/// Lightweight scatter plot for the 2D PCA map. Rendering is custom so a few thousand
/// points do not create a control per point.
/// </summary>
public sealed class VectorMapControl : Control
{
    public static readonly StyledProperty<IReadOnlyList<VectorMapPoint>?> PointsProperty =
        AvaloniaProperty.Register<VectorMapControl, IReadOnlyList<VectorMapPoint>?>(nameof(Points));

    public IReadOnlyList<VectorMapPoint>? Points
    {
        get => GetValue(PointsProperty);
        set => SetValue(PointsProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PointsProperty)
        {
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        IReadOnlyList<VectorMapPoint>? points = Points;
        if (points is null || points.Count == 0)
        {
            return;
        }

        double width = Bounds.Width;
        double height = Bounds.Height;
        if (width <= 0 || height <= 0)
        {
            return;
        }

        const double padding = 12;
        var gridPen = new Pen(new SolidColorBrush(Color.Parse("#E2E8E3")), 1);
        for (int index = 1; index < 5; index++)
        {
            double x = width * index / 5;
            double y = height * index / 5;
            context.DrawLine(gridPen, new Point(x, padding), new Point(x, height - padding));
            context.DrawLine(gridPen, new Point(padding, y), new Point(width - padding, y));
        }

        Dictionary<string, IBrush> brushes = points
            .Select(point => point.ColorHex)
            .Distinct(StringComparer.Ordinal)
            .ToDictionary(color => color, color => (IBrush)new SolidColorBrush(Color.Parse(color)), StringComparer.Ordinal);
        double radius = points.Count > 900 ? 2.1 : points.Count > 300 ? 2.7 : 3.3;
        foreach (VectorMapPoint point in points)
        {
            double x = padding + point.X * (width - padding * 2);
            double y = padding + (1 - point.Y) * (height - padding * 2);
            context.DrawEllipse(brushes[point.ColorHex], null, new Point(x, y), radius, radius);
        }
    }
}
