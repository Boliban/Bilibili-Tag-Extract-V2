using BilibiliTagExtract.Infrastructure.Storage;

namespace BilibiliTagExtract.App.ViewModels;

public sealed class SettingsViewModel : PageViewModel
{
    public override string Eyebrow => "SETTINGS";

    public override string Title => "设置";

    public override string Description => "查看预留的数据目录、模型和接口配置。当前页面只读。";

    public string DataDirectory => AppPaths.GetDataDirectory();
}
