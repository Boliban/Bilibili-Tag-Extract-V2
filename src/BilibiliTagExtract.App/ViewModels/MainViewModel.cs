using System.Collections.ObjectModel;
using Avalonia;
using BilibiliTagExtract.App.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BilibiliTagExtract.App.ViewModels;

public sealed partial class MainViewModel : ViewModelBase
{
    private PageViewModel _currentPage = null!;

    public MainViewModel(AppServices services)
    {
        (string Title, string Monogram, PageViewModel Page)[] pageSpecs =
        [
            ("总览", "总", new OverviewViewModel(services)),
            ("视频库", "库", new VideosViewModel(services)),
            ("类别管理", "类", new CategoriesViewModel(services)),
            ("智能分类", "分", new ClassifyViewModel(services)),
            ("相似视频", "似", new SimilarViewModel(services)),
            ("模型训练", "训", new TrainingViewModel(services)),
            ("分析", "析", new AnalyticsViewModel(services)),
            ("设置", "设", new SettingsViewModel(services)),
        ];

        var items = new List<NavigationItem>(pageSpecs.Length);
        foreach ((string title, string monogram, PageViewModel page) in pageSpecs)
        {
            NavigationItem? item = null;
            item = new NavigationItem
            {
                Title = title,
                Monogram = monogram,
                Page = page,
                SelectCommand = new AsyncRelayCommand(() => SelectAsync(item!)),
            };
            items.Add(item);
        }

        Navigation = new ReadOnlyCollection<NavigationItem>(items);
        _ = SelectAsync(Navigation[0]);
    }

    public IReadOnlyList<NavigationItem> Navigation { get; }

    [ObservableProperty]
    public partial bool IsSidebarExpanded { get; set; } = true;

    [ObservableProperty]
    public partial double SidebarWidth { get; set; } = 236;

    [ObservableProperty]
    public partial Thickness SidebarMargin { get; set; } = new(18, 24, 18, 20);

    [ObservableProperty]
    public partial string SidebarToggleGlyph { get; set; } = "‹";

    public PageViewModel CurrentPage
    {
        get => _currentPage;
        private set => SetProperty(ref _currentPage, value);
    }

    [RelayCommand]
    private void ToggleSidebar()
    {
        IsSidebarExpanded = !IsSidebarExpanded;
        SidebarWidth = IsSidebarExpanded ? 236 : 92;
        SidebarMargin = IsSidebarExpanded ? new Thickness(18, 24, 18, 20) : new Thickness(12, 24, 12, 20);
        SidebarToggleGlyph = IsSidebarExpanded ? "‹" : "›";
        foreach (NavigationItem item in Navigation)
        {
            item.IsTitleVisible = IsSidebarExpanded;
            item.IsCompact = !IsSidebarExpanded;
        }
    }

    private async Task SelectAsync(NavigationItem selected)
    {
        foreach (NavigationItem item in Navigation)
        {
            item.IsActive = ReferenceEquals(item, selected);
        }

        CurrentPage = selected.Page;
        try
        {
            await selected.Page.RefreshAsync();
        }
        catch (Exception exception)
        {
            selected.Page.StatusMessage = "刷新失败：" + exception.Message;
        }
    }
}
