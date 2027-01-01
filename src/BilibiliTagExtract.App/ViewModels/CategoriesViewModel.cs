using BilibiliTagExtract.Core.Categories;

namespace BilibiliTagExtract.App.ViewModels;

public sealed class CategoriesViewModel : PageViewModel
{
    public override string Eyebrow => "TAXONOMY";

    public override string Title => "类别管理";

    public override string Description => "自定义类别名称、描述和颜色；描述会参与零样本分类。当前为只读的起始类别。";

    public IReadOnlyList<CategoryCardItem> Categories { get; } =
        StarterCategories.All.Select(CategoryCardItem.From).ToArray();

    public int CategoryCount => Categories.Count;
}
