using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BilibiliTagExtract.App.ViewModels;

public sealed class MainViewModel : ViewModelBase
{
    private PageViewModel _currentPage = null!;

    public MainViewModel()
    {
        (string Title, string Monogram, PageViewModel Page)[] pageSpecs =
        [
            ("总览", "总", new OverviewViewModel()),
            ("视频库", "库", new VideosViewModel()),
            ("类别管理", "类", new CategoriesViewModel()),
            ("智能分类", "分", new ClassifyViewModel()),
            ("相似视频", "似", new SimilarViewModel()),
            ("模型训练", "训", new TrainingViewModel()),
            ("分析", "析", new AnalyticsViewModel()),
            ("设置", "设", new SettingsViewModel()),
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
                SelectCommand = new RelayCommand(() => Select(item!)),
            };
            items.Add(item);
        }

        Navigation = new ReadOnlyCollection<NavigationItem>(items);
        Select(Navigation[0]);
    }

    public IReadOnlyList<NavigationItem> Navigation { get; }

    public PageViewModel CurrentPage
    {
        get => _currentPage;
        private set => SetProperty(ref _currentPage, value);
    }

    private void Select(NavigationItem selected)
    {
        foreach (NavigationItem item in Navigation)
        {
            item.IsActive = ReferenceEquals(item, selected);
        }

        CurrentPage = selected.Page;
    }
}
