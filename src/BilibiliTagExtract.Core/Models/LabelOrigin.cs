namespace BilibiliTagExtract.Core.Models;

public enum LabelOrigin
{
    Manual,
    Llm,
    ZeroShot,
    Model,
    Similarity,
}

public static class LabelOriginExtensions
{
    public static string ToStorageValue(this LabelOrigin origin) =>
        origin switch
        {
            LabelOrigin.Manual => "manual",
            LabelOrigin.Llm => "llm",
            LabelOrigin.ZeroShot => "zero_shot",
            LabelOrigin.Model => "model",
            LabelOrigin.Similarity => "similarity",
            _ => throw new ArgumentOutOfRangeException(nameof(origin)),
        };

    public static LabelOrigin ParseStorageValue(string value) =>
        value switch
        {
            "manual" => LabelOrigin.Manual,
            "llm" => LabelOrigin.Llm,
            "zero_shot" => LabelOrigin.ZeroShot,
            "model" => LabelOrigin.Model,
            "similarity" => LabelOrigin.Similarity,
            _ => throw new FormatException($"未知的标签来源：{value}"),
        };

    public static string ToDisplayName(this LabelOrigin origin) =>
        origin switch
        {
            LabelOrigin.Manual => "人工",
            LabelOrigin.Llm => "LLM",
            LabelOrigin.ZeroShot => "零样本",
            LabelOrigin.Model => "分类头",
            LabelOrigin.Similarity => "相似视频",
            _ => origin.ToString(),
        };
}
