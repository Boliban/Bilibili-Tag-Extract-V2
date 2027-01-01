using BilibiliTagExtract.Core.Categories;

namespace BilibiliTagExtract.Core.Classification;

public sealed record CategoryPrototype(CategoryDefinition Category, float[] Vector);

public sealed record CategoryScore(CategoryDefinition Category, float Score);
