namespace BilibiliTagExtract.App.ViewModels;

public sealed class AnalyticsViewModel : PageViewModel
{
    public override string Eyebrow => "ANALYTICS";

    public override string Title => "分析";

    public override string Description => "查看类别分布、分类方式、置信度和时间趋势。当前没有可分析的数据。";
}
