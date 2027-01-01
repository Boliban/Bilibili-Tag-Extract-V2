namespace BilibiliTagExtract.Core.Categories;

/// <summary>
/// V2 首次使用时的起始类别。名称取自 V1 默认类别；描述为 V2 新增，
/// 供后续 embedding 零样本分类构造类别原型。用户可在此基础上增删改。
/// </summary>
public static class StarterCategories
{
    public static IReadOnlyList<CategoryDefinition> All { get; } =
    [
        new("starter-tech", "科技", "数码、软件、计算机、机械与汽车等工具和工程内容。", "#2E7D6E", 1),
        new("starter-life", "生活", "日常记录、吃住行、家居、健身、手工与穿搭。", "#4F7BD9", 2),
        new("starter-games", "游戏", "游戏实况、攻略、赛事、版本资讯与玩家讨论。", "#7A61C7", 3),
        new("starter-music", "音乐", "歌曲、演奏、翻唱、现场与音乐教学。", "#C65D86", 4),
        new("starter-cats", "猫咪", "以猫为主角或主要记录对象的视频。", "#D98A3F", 5),
        new("starter-remix", "鬼畜", "鬼畜、音MAD、恶搞配音与二创整活。", "#CC5656", 6),
        new("starter-screen", "影视", "影视解说、剪辑、短片、预告与影视杂谈。", "#3C7EA8", 7),
        new("starter-knowledge", "知识", "科学、历史、法律、财经、心理与学习方法。", "#3D8A57", 8),
        new("system-other", "其他", "无法归入以上类别的视频。", "#78847F", 9, IsSystem: true),
        new("starter-ai", "AI", "人工智能、机器学习、AI 工具与 AI 生成内容。", "#2C8FA3", 10),
        new("starter-dogs", "狗狗", "以狗为主角或主要记录对象的视频。", "#B1763A", 11),
        new("starter-camera", "相机", "相机、镜头、摄影器材与拍摄技巧。", "#5C6D80", 12),
    ];
}
