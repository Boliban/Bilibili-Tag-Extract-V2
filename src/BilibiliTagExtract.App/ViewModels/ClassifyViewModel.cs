namespace BilibiliTagExtract.App.ViewModels;

public sealed class ClassifyViewModel : PageViewModel
{
    public override string Eyebrow => "CLASSIFY";

    public override string Title => "智能分类";

    public override string Description => "按需选择 embedding 零样本分类、LLM 辅助标注或已训练的模型。当前未接入执行接口。";
}
