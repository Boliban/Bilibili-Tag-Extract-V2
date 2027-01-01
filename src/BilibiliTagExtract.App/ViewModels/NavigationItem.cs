using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BilibiliTagExtract.App.ViewModels;

public sealed partial class NavigationItem : ObservableObject
{
    public required string Title { get; init; }

    public required string Monogram { get; init; }

    public required PageViewModel Page { get; init; }

    public required ICommand SelectCommand { get; init; }

    [ObservableProperty]
    public partial bool IsActive { get; set; }

    [ObservableProperty]
    public partial bool IsTitleVisible { get; set; } = true;

    [ObservableProperty]
    public partial bool IsCompact { get; set; }
}
