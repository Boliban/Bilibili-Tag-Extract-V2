using System.Globalization;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using BilibiliTagExtract.Core.Categories;

namespace BilibiliTagExtract.App.ViewModels;

/// <summary>Presentation-only projection of a category. It keeps Avalonia brush types out of Core.</summary>
public sealed class CategoryCardItem
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    public required string Description { get; init; }

    public required IBrush AccentBrush { get; init; }

    public required string IndexLabel { get; init; }

    public required int SortOrder { get; init; }

    public required string ColorHex { get; init; }

    public required bool IsSystem { get; init; }

    public static CategoryCardItem From(CategoryDefinition definition)
    {
        return new CategoryCardItem
        {
            Id = definition.Id,
            Name = definition.Name,
            Description = definition.Description,
            AccentBrush = new ImmutableSolidColorBrush(Color.Parse(definition.ColorHex)),
            IndexLabel = definition.SortOrder.ToString("00", CultureInfo.InvariantCulture),
            SortOrder = definition.SortOrder,
            ColorHex = definition.ColorHex,
            IsSystem = definition.IsSystem,
        };
    }
}
