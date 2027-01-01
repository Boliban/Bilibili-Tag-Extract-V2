using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using BilibiliTagExtract.App.Services;
using BilibiliTagExtract.App.ViewModels;
using BilibiliTagExtract.App.Views;

namespace BilibiliTagExtract.App;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            try
            {
                var services = new AppServices();
                desktop.MainWindow = new MainWindow
                {
                    DataContext = new MainViewModel(services),
                };
            }
            catch (Exception exception)
            {
                desktop.MainWindow = new Window
                {
                    Title = "Bilibili Tag Extract V2 - 启动失败",
                    Width = 700,
                    Height = 360,
                    WindowStartupLocation = WindowStartupLocation.CenterScreen,
                    Content = new TextBlock
                    {
                        Text = "无法初始化本地数据目录：\n\n" + exception.Message +
                               "\n\n请检查 AppPaths 的数据目录，或设置 BILITAGE_V2_DATA_DIR 后重试。",
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(32),
                        FontSize = 15,
                        LineHeight = 26,
                    },
                };
            }
        }

        base.OnFrameworkInitializationCompleted();
    }
}
