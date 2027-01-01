using BilibiliTagExtract.Core.Categories;
using BilibiliTagExtract.Core.Embeddings;
using BilibiliTagExtract.Core.Models;

namespace BilibiliTagExtract.Tests;

public sealed class EmbeddingTextBuilderTests
{
    [Fact]
    public void Video_text_is_stable_and_does_not_depend_on_tag_order_or_cover()
    {
        VideoRecord first = new(1, "BV1", "标题", "科技", "https://example.test/a.jpg", ["软件", "编程", "软件"], 100, "作者");
        VideoRecord second = first with { CoverUrl = "https://example.test/b.jpg", Tags = ["编程", "软件"] };

        string text = EmbeddingTextBuilder.BuildVideoText(first);

        Assert.Equal(text, EmbeddingTextBuilder.BuildVideoText(second));
        Assert.Contains("标题：标题", text);
        Assert.Contains("分区：科技", text);
        Assert.Equal("编程，软件", text.Split('\n')[2]["标签：".Length..]);
        Assert.DoesNotContain("example.test", text);
        Assert.Equal(64, EmbeddingTextBuilder.VideoTextHash(text).Length);
    }

    [Fact]
    public void Empty_fields_use_placeholders()
    {
        VideoRecord video = new(1, "BV1", " ", "", null, [], 0, null);

        string text = EmbeddingTextBuilder.BuildVideoText(video);

        Assert.Equal("标题：-\n分区：-\n标签：-", text);
    }

    [Fact]
    public void Category_text_includes_name_and_description()
    {
        CategoryDefinition category = new("id", "测试", "用于测试的描述", "#112233", 1);
        string text = EmbeddingTextBuilder.BuildCategoryText(category);
        Assert.Contains("类别名称：测试", text);
        Assert.Contains("类别描述：用于测试的描述", text);
    }
}
