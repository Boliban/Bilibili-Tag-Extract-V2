using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using BilibiliTagExtract.App.ViewModels;

namespace BilibiliTagExtract.App.Views;

public partial class VideosView : UserControl
{
    public VideosView()
    {
        InitializeComponent();
    }

    private async void OnImportClick(object? sender, RoutedEventArgs e)
    {
        TopLevel? topLevel = TopLevel.GetTopLevel(this);
        if (topLevel?.StorageProvider is null || DataContext is not VideosViewModel viewModel)
        {
            return;
        }

        IReadOnlyList<IStorageFile> files = await topLevel.StorageProvider.OpenFilePickerAsync(
            new FilePickerOpenOptions
            {
                Title = "选择 V1 合并历史 JSON",
                AllowMultiple = false,
                FileTypeFilter =
                [
                    new FilePickerFileType("V1 合并 JSON")
                    {
                        Patterns = ["*.json"],
                    },
                ],
            });
        if (files.Count == 0)
        {
            return;
        }

        string? path = files[0].TryGetLocalPath();
        if (path is not null)
        {
            await viewModel.ImportFromFileAsync(path);
        }
    }
}
