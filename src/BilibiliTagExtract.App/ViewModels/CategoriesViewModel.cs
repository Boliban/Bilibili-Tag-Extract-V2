using System.Collections.ObjectModel;
using BilibiliTagExtract.App.Services;
using BilibiliTagExtract.Core.Categories;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BilibiliTagExtract.App.ViewModels;

public sealed partial class CategoriesViewModel(AppServices services) : PageViewModel
{
    public override string Eyebrow => "TAXONOMY";

    public override string Title => "类别管理";

    public override string Description => "类别名称和描述用于零样本分类；“其他”是 V3 LLM 提示词的固定兜底类别。";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditorVisible), nameof(IsNameReadOnly), nameof(EditorHeading), nameof(EditorHint))]
    public partial CategoryCardItem? SelectedCategory { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditorVisible), nameof(IsNameReadOnly), nameof(EditorHeading), nameof(EditorHint))]
    public partial bool IsNew { get; set; }

    [ObservableProperty]
    public partial string EditorName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EditorDescription { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EditorColorHex { get; set; } = "#1D7A6A";

    [ObservableProperty]
    public partial int CategoryCount { get; set; }

    public ObservableCollection<CategoryCardItem> Categories { get; } = [];

    public bool IsEditorVisible => SelectedCategory is not null || IsNew;

    public bool IsNameReadOnly => !IsNew && SelectedCategory?.IsSystem == true;

    public string EditorHeading => IsNew ? "新增类别" : SelectedCategory?.IsSystem == true ? "编辑兜底类别" : "编辑类别";

    public string EditorHint => IsNew
        ? "新类别会立即参与零样本分类；已保存的 LLM 标签不会自动更新。"
        : SelectedCategory?.IsSystem == true
            ? "系统兜底类别不能改名或移除；可以调整描述与颜色。"
            : "修改名称或描述后，下次零样本分类只重算类别原型和标签。";

    public override Task RefreshAsync()
    {
        LoadCategories(SelectedCategory?.Id);
        return Task.CompletedTask;
    }

    partial void OnSelectedCategoryChanged(CategoryCardItem? value)
    {
        if (value is null)
        {
            return;
        }

        IsNew = false;
        EditorName = value.Name;
        EditorDescription = value.Description;
        EditorColorHex = value.ColorHex;
    }

    [RelayCommand]
    private void StartAdd()
    {
        SelectedCategory = null;
        IsNew = true;
        EditorName = string.Empty;
        EditorDescription = string.Empty;
        EditorColorHex = "#1D7A6A";
        StatusMessage = "填写新类别的名称、描述和颜色，然后保存。";
    }

    [RelayCommand]
    private async Task SaveCategoryAsync()
    {
        await RunBusyAsync(async (cancellationToken, _) =>
        {
            bool wasNew = IsNew || SelectedCategory is null;
            string? savedId = null;
            await Task.Run(() =>
            {
                if (wasNew)
                {
                    CategoryDefinition added = services.Store.AddCategory(
                        EditorName,
                        EditorDescription,
                        EditorColorHex);
                    savedId = added.Id;
                }
                else
                {
                    CategoryCardItem existing = SelectedCategory!;
                    services.Store.UpdateCategory(new CategoryDefinition(
                        existing.Id,
                        EditorName,
                        EditorDescription,
                        EditorColorHex,
                        existing.SortOrder,
                        existing.IsSystem));
                    savedId = existing.Id;
                }
            }, cancellationToken);

            IsNew = false;
            LoadCategories(savedId);
            StatusMessage = wasNew ? "类别已新增。" : "类别已保存。";
        });
    }

    private void LoadCategories(string? selectedId)
    {
        IReadOnlyList<CategoryDefinition> categories = services.Store.GetCategories();
        Categories.Clear();
        foreach (CategoryDefinition category in categories)
        {
            Categories.Add(CategoryCardItem.From(category));
        }

        CategoryCount = Categories.Count;
        SelectedCategory = Categories.FirstOrDefault(item => item.Id == selectedId) ?? Categories.FirstOrDefault();
    }

}
