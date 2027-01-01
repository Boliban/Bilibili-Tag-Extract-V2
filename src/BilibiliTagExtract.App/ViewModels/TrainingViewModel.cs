namespace BilibiliTagExtract.App.ViewModels;

public sealed class TrainingViewModel : PageViewModel
{
    public override string Eyebrow => "TRAIN";

    public override string Title => "模型训练";

    public override string Description => "用 LLM 结果和人工修正训练轻量分类头，保留验证指标和标签来源。当前未接入训练。";
}
