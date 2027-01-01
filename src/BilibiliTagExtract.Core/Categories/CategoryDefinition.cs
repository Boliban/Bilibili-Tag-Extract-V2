namespace BilibiliTagExtract.Core.Categories;

/// <summary>
/// 用户可编辑的类别定义。Id 在重命名时保持稳定；名称用于提示词和界面显示。
/// 持久化与校验将在类别管理功能中实现，这里先固定领域字段。
/// </summary>
public sealed record CategoryDefinition(
    string Id,
    string Name,
    string Description,
    string ColorHex,
    int SortOrder,
    bool IsSystem = false);
