using BilibiliTagExtract.Infrastructure.Import;

namespace BilibiliTagExtract.Tests;

public sealed class V1HistoryImporterTests
{
    [Fact]
    public void Parses_archive_rows_and_both_detail_tag_shapes()
    {
        using TestDataDirectory directory = new();
        string path = Path.Combine(directory.Path, "history.json");
        File.WriteAllText(path, """
            [
              {"business":"archive","bvid":"BV1","title":"猫","tag_name":"汪星人","cover":"http://example.test/a.jpg","view_at":1788226060,"author_name":"UP","detail_tags":["金毛",{"tag_id":1,"tag_name":"小狗"}]},
              {"business":"archive","bvid":"BV2","title":"重复","tag_name":"科技","detail_tags":["软件"]},
              {"business":"archive","bvid":"BV2","title":"后一条覆盖","tag_name":"知识","detail_tags":[]},
              {"business":"live","bvid":"BV3","title":"直播"},
              {"business":"archive","bvid":" ","title":"无效"}
            ]
            """);

        V1ImportResult result = V1HistoryImporter.ParseFile(path);

        Assert.Equal(5, result.SourceRecords);
        Assert.Equal(2, result.SkippedRecords);
        Assert.Equal(2, result.Videos.Count);
        Assert.Equal("BV1", result.Videos[0].Bvid);
        Assert.Equal(["金毛", "小狗"], result.Videos[0].Tags);
        Assert.Equal(1788226060, result.Videos[0].ViewAt);
        Assert.Equal("后一条覆盖", result.Videos.Single(video => video.Bvid == "BV2").Title);
    }

    [Fact]
    public void Rejects_non_array_input()
    {
        using TestDataDirectory directory = new();
        string path = Path.Combine(directory.Path, "bad.json");
        File.WriteAllText(path, "{\"business\":\"archive\"}");

        Assert.Throws<InvalidDataException>(() => V1HistoryImporter.ParseFile(path));
    }
}
