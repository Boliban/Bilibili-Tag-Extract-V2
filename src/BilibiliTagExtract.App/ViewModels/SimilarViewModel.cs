namespace BilibiliTagExtract.App.ViewModels;

public sealed class SimilarViewModel : PageViewModel
{
    public override string Eyebrow => "VECTOR SEARCH";

    public override string Title => "相似视频";

    public override string Description => "复用已保存的向量寻找相似视频，并按邻居标签生成归类建议。当前未接入检索。";
}
