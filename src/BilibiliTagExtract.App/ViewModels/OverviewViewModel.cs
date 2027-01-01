using BilibiliTagExtract.Core.Categories;

namespace BilibiliTagExtract.App.ViewModels;

public sealed class OverviewViewModel : PageViewModel
{
    public override string Eyebrow => "WORKBENCH";

    public override string Title => "总览";

    public override string Description => "从 V1 合并文件开始，建立自己的视频分类体系。";

    public int VideoCount => 0;

    public int CategoryCount => StarterCategories.All.Count;

    public int VectorCount => 0;

    public string LlmStatus => "—";
}
