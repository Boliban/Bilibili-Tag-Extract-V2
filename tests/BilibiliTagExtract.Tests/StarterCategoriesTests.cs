using BilibiliTagExtract.Core.Categories;

namespace BilibiliTagExtract.Tests;

public sealed class StarterCategoriesTests
{
    [Fact]
    public void Categories_have_unique_ids_and_names()
    {
        IReadOnlyList<CategoryDefinition> categories = StarterCategories.All;

        Assert.Equal(12, categories.Count);
        Assert.Equal(categories.Count, categories.Select(category => category.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(categories.Count, categories.Select(category => category.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void Categories_have_complete_display_metadata()
    {
        foreach (CategoryDefinition category in StarterCategories.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(category.Name));
            Assert.True(category.Name.Length <= 24, $"{category.Id} 的类别名超过 24 个字符。");
            Assert.False(string.IsNullOrWhiteSpace(category.Description));
            Assert.Matches("^#[0-9A-Fa-f]{6}$", category.ColorHex);
        }

        int[] sortOrders = StarterCategories.All.Select(category => category.SortOrder).ToArray();
        Assert.Equal(sortOrders.Length, sortOrders.Distinct().Count());
        Assert.Equal(sortOrders.OrderBy(value => value), sortOrders);
    }

    [Fact]
    public void Other_category_is_available_as_fallback()
    {
        CategoryDefinition other = Assert.Single(StarterCategories.All, category => category.IsSystem);
        Assert.Equal("system-other", other.Id);
        Assert.Equal("其他", other.Name);
    }
}
