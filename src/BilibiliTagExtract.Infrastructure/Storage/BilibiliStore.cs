using System.Globalization;
using System.Text.RegularExpressions;
using BilibiliTagExtract.Core.Categories;
using BilibiliTagExtract.Core.Models;
using Microsoft.Data.Sqlite;

namespace BilibiliTagExtract.Infrastructure.Storage;

public sealed record VideoImportSummary(int SourceRecords, int UniqueRecords, int Inserted, int Updated, int Skipped);

public sealed record VideoListRow(
    long Id,
    string Bvid,
    string Title,
    string PartitionName,
    long ViewAt,
    string? AuthorName,
    string? CategoryId,
    string? CategoryName,
    LabelOrigin? Origin,
    double? Score,
    string? CoverUrl = null,
    IReadOnlyList<string>? Tags = null);

public sealed record StoredEmbedding(long VideoId, string ModelId, int Dimension, string TextHash, float[] Vector);

public sealed record VideoLabelRow(long VideoId, string CategoryId, LabelOrigin Origin, double? Score, string? SourceRef);

public sealed record TrainingExample(long VideoId, string CategoryId, string CategoryName, float[] Vector);

public sealed record ModelArtifactRow(
    long Id,
    string Version,
    string ArtifactPath,
    string EmbeddingModelId,
    string CategorySetHash,
    string TrainedAt,
    double Accuracy,
    double MacroF1,
    int SampleCount,
    int CategoryCount,
    string ArtifactHash,
    string DatasetHash,
    string? MetricsJson,
    bool IsActive);

/// <summary>
/// SQLite-backed store for the V2 MVP. Each public method opens a short-lived connection;
/// writes run in explicit transactions and never touch the V1 directory.
/// </summary>
public sealed class BilibiliStore
{
    private static readonly Regex ColorRegex = new("^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);
    private readonly string _databasePath;

    public BilibiliStore(string dataDirectory)
    {
        if (string.IsNullOrWhiteSpace(dataDirectory))
        {
            throw new ArgumentException("数据目录不能为空。", nameof(dataDirectory));
        }

        DataDirectory = Path.GetFullPath(dataDirectory);
        _databasePath = Path.Combine(DataDirectory, "bilitage.db");
    }

    public string DataDirectory { get; }

    public string DatabasePath => _databasePath;

    public void Initialize()
    {
        Directory.CreateDirectory(DataDirectory);
        using SqliteConnection connection = OpenConnection();
        using (SqliteCommand pragma = connection.CreateCommand())
        {
            pragma.CommandText = "PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL;";
            pragma.ExecuteNonQuery();
        }

        int currentVersion;
        using (SqliteCommand check = connection.CreateCommand())
        {
            check.CommandText = "SELECT name FROM sqlite_master WHERE type='table' AND name='schema_migrations';";
            if (check.ExecuteScalar() is null)
            {
                currentVersion = 0;
            }
            else
            {
                using SqliteCommand version = connection.CreateCommand();
                version.CommandText = "SELECT COALESCE(MAX(version), 0) FROM schema_migrations;";
                currentVersion = Convert.ToInt32(version.ExecuteScalar(), CultureInfo.InvariantCulture);
            }
        }

        if (currentVersion == 0)
        {
            using SqliteTransaction transaction = connection.BeginTransaction();
            using SqliteCommand create = connection.CreateCommand();
            create.Transaction = transaction;
            create.CommandText = SchemaV1;
            create.ExecuteNonQuery();
            using SqliteCommand mark = connection.CreateCommand();
            mark.Transaction = transaction;
            mark.CommandText = "INSERT INTO schema_migrations(version, applied_at) VALUES (1, $now);";
            mark.Parameters.AddWithValue("$now", Now());
            mark.ExecuteNonQuery();
            transaction.Commit();
            currentVersion = 1;
        }

        if (currentVersion < 2)
        {
            using SqliteTransaction transaction = connection.BeginTransaction();
            using SqliteCommand migration = connection.CreateCommand();
            migration.Transaction = transaction;
            migration.CommandText = MigrationV2;
            migration.ExecuteNonQuery();
            using SqliteCommand mark = connection.CreateCommand();
            mark.Transaction = transaction;
            mark.CommandText = "INSERT INTO schema_migrations(version, applied_at) VALUES (2, $now);";
            mark.Parameters.AddWithValue("$now", Now());
            mark.ExecuteNonQuery();
            transaction.Commit();
            currentVersion = 2;
        }

        if (currentVersion > 2)
        {
            throw new InvalidOperationException($"数据库模式版本 {currentVersion} 高于当前程序支持的版本 2。");
        }

        SeedCategoriesIfEmpty(connection);
    }

    public IReadOnlyList<CategoryDefinition> GetCategories(bool includeArchived = false)
    {
        using SqliteConnection connection = OpenConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = includeArchived
            ? "SELECT id, name, description, color_hex, sort_order, is_system FROM categories ORDER BY sort_order, id;"
            : "SELECT id, name, description, color_hex, sort_order, is_system FROM categories WHERE archived_at IS NULL ORDER BY sort_order, id;";
        var result = new List<CategoryDefinition>();
        using SqliteDataReader reader = command.ExecuteReader();
        while (reader.Read())
        {
            result.Add(ReadCategory(reader));
        }

        return result;
    }

    public CategoryDefinition AddCategory(string name, string description, string colorHex)
    {
        string normalizedName = ValidateCategory(name, description, colorHex);
        using SqliteConnection connection = OpenConnection();
        using SqliteTransaction transaction = connection.BeginTransaction();
        string id = Guid.NewGuid().ToString("N");
        try
        {
            using SqliteCommand command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText =
                "INSERT INTO categories(id, name, description, color_hex, sort_order, is_system, created_at, updated_at) " +
                "VALUES ($id, $name, $description, $color, " +
                "(SELECT COALESCE(MAX(sort_order), 0) + 1 FROM categories), 0, $now, $now);";
            command.Parameters.AddWithValue("$id", id);
            command.Parameters.AddWithValue("$name", normalizedName);
            command.Parameters.AddWithValue("$description", description.Trim());
            command.Parameters.AddWithValue("$color", colorHex.Trim());
            command.Parameters.AddWithValue("$now", Now());
            command.ExecuteNonQuery();
            transaction.Commit();
        }
        catch (SqliteException exception) when (exception.SqliteErrorCode == 19)
        {
            throw new InvalidOperationException($"类别名称“{normalizedName}”已存在。", exception);
        }

        using SqliteCommand read = connection.CreateCommand();
        read.CommandText = "SELECT id, name, description, color_hex, sort_order, is_system FROM categories WHERE id = $id;";
        read.Parameters.AddWithValue("$id", id);
        using SqliteDataReader reader = read.ExecuteReader();
        return reader.Read() ? ReadCategory(reader) : throw new InvalidOperationException("新类别写入后未能读取。");
    }

    public void UpdateCategory(CategoryDefinition category)
    {
        ArgumentNullException.ThrowIfNull(category);
        string normalizedName = ValidateCategory(category.Name, category.Description, category.ColorHex);
        using SqliteConnection connection = OpenConnection();
        using SqliteTransaction transaction = connection.BeginTransaction();
        try
        {
            using SqliteCommand command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText =
                "UPDATE categories SET name = $name, description = $description, color_hex = $color, updated_at = $now " +
                "WHERE id = $id AND archived_at IS NULL AND (is_system = 0 OR name = $name);";
            command.Parameters.AddWithValue("$name", normalizedName);
            command.Parameters.AddWithValue("$description", category.Description.Trim());
            command.Parameters.AddWithValue("$color", category.ColorHex.Trim());
            command.Parameters.AddWithValue("$now", Now());
            command.Parameters.AddWithValue("$id", category.Id);
            int rows = command.ExecuteNonQuery();
            if (rows == 0)
            {
                bool exists = CategoryExists(connection, transaction, category.Id);
                throw new InvalidOperationException(exists
                    ? "系统兜底类别“其他”不能改名，或者类别已被归档。"
                    : "类别不存在或可能已被删除。");
            }

            transaction.Commit();
        }
        catch (SqliteException exception) when (exception.SqliteErrorCode == 19)
        {
            throw new InvalidOperationException($"类别名称“{normalizedName}”已存在。", exception);
        }
    }

    public void ArchiveCategory(string id)
    {
        using SqliteConnection connection = OpenConnection();
        using SqliteTransaction transaction = connection.BeginTransaction();
        using SqliteCommand check = connection.CreateCommand();
        check.Transaction = transaction;
        check.CommandText = "SELECT is_system FROM categories WHERE id = $id AND archived_at IS NULL;";
        check.Parameters.AddWithValue("$id", id);
        object? scalar = check.ExecuteScalar();
        if (scalar is null)
        {
            throw new InvalidOperationException("类别不存在或已经归档。");
        }

        if (Convert.ToInt32(scalar, CultureInfo.InvariantCulture) == 1)
        {
            throw new InvalidOperationException("系统兜底类别“其他”不能归档。");
        }

        using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "UPDATE categories SET archived_at = $now, updated_at = $now WHERE id = $id;";
        command.Parameters.AddWithValue("$now", Now());
        command.Parameters.AddWithValue("$id", id);
        command.ExecuteNonQuery();
        transaction.Commit();
    }

    public VideoImportSummary ImportVideos(IReadOnlyList<VideoRecord> videos, string sourceFile)
    {
        ArgumentNullException.ThrowIfNull(videos);
        using SqliteConnection connection = OpenConnection();
        using SqliteTransaction transaction = connection.BeginTransaction();
        var existing = new HashSet<string>(StringComparer.Ordinal);
        using (SqliteCommand readExisting = connection.CreateCommand())
        {
            readExisting.Transaction = transaction;
            readExisting.CommandText = "SELECT bvid FROM videos;";
            using SqliteDataReader reader = readExisting.ExecuteReader();
            while (reader.Read())
            {
                existing.Add(reader.GetString(0));
            }
        }

        int inserted = 0;
        int updated = 0;
        using SqliteCommand upsert = connection.CreateCommand();
        upsert.Transaction = transaction;
        upsert.CommandText =
            "INSERT INTO videos(bvid, title, partition_name, cover_url, view_at, author_name, source_file, imported_at) " +
            "VALUES ($bvid, $title, $partition, $cover, $viewAt, $author, $source, $now) " +
            "ON CONFLICT(bvid) DO UPDATE SET title = excluded.title, partition_name = excluded.partition_name, " +
            "cover_url = excluded.cover_url, view_at = excluded.view_at, author_name = excluded.author_name, " +
            "source_file = excluded.source_file, imported_at = excluded.imported_at RETURNING id;";
        using SqliteCommand deleteTags = connection.CreateCommand();
        deleteTags.Transaction = transaction;
        deleteTags.CommandText = "DELETE FROM video_tags WHERE video_id = $id;";
        using SqliteCommand insertTag = connection.CreateCommand();
        insertTag.Transaction = transaction;
        insertTag.CommandText = "INSERT INTO video_tags(video_id, position, tag) VALUES ($id, $position, $tag);";

        foreach (VideoRecord video in videos)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(video.Bvid);
            upsert.Parameters.Clear();
            upsert.Parameters.AddWithValue("$bvid", video.Bvid.Trim());
            upsert.Parameters.AddWithValue("$title", (video.Title ?? string.Empty).Trim());
            upsert.Parameters.AddWithValue("$partition", (video.PartitionName ?? string.Empty).Trim());
            upsert.Parameters.AddWithValue("$cover", (object?)video.CoverUrl ?? DBNull.Value);
            upsert.Parameters.AddWithValue("$viewAt", video.ViewAt);
            upsert.Parameters.AddWithValue("$author", (object?)video.AuthorName ?? DBNull.Value);
            upsert.Parameters.AddWithValue("$source", sourceFile);
            upsert.Parameters.AddWithValue("$now", Now());
            long id = Convert.ToInt64(upsert.ExecuteScalar(), CultureInfo.InvariantCulture);
            if (existing.Add(video.Bvid.Trim()))
            {
                inserted++;
            }
            else
            {
                updated++;
            }

            deleteTags.Parameters.Clear();
            deleteTags.Parameters.AddWithValue("$id", id);
            deleteTags.ExecuteNonQuery();
            for (int position = 0; position < video.Tags.Count; position++)
            {
                if (string.IsNullOrWhiteSpace(video.Tags[position]))
                {
                    continue;
                }

                insertTag.Parameters.Clear();
                insertTag.Parameters.AddWithValue("$id", id);
                insertTag.Parameters.AddWithValue("$position", position);
                insertTag.Parameters.AddWithValue("$tag", video.Tags[position].Trim());
                insertTag.ExecuteNonQuery();
            }
        }

        transaction.Commit();
        return new VideoImportSummary(videos.Count, videos.Count, inserted, updated, 0);
    }

    public int GetVideoCount(string? search = null)
    {
        string term = (search ?? string.Empty).Trim();
        string pattern = "%" + term.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
        using SqliteConnection connection = OpenConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            "SELECT COUNT(*) FROM videos v WHERE $term = '' OR v.title LIKE $pattern ESCAPE '\\' " +
            "OR v.bvid LIKE $pattern ESCAPE '\\' OR v.partition_name LIKE $pattern ESCAPE '\\';";
        command.Parameters.AddWithValue("$term", term);
        command.Parameters.AddWithValue("$pattern", pattern);
        return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    public IReadOnlyList<VideoListRow> GetVideoRows(string? search = null, int limit = 200, int offset = 0)
    {
        string term = (search ?? string.Empty).Trim();
        string pattern = "%" + term.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
        using SqliteConnection connection = OpenConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            "SELECT v.id, v.bvid, v.title, v.partition_name, v.view_at, v.author_name, c.id, c.name, l.origin, l.score, v.cover_url " +
            "FROM videos v LEFT JOIN labels l ON l.video_id = v.id LEFT JOIN categories c ON c.id = l.category_id " +
            "WHERE $term = '' OR v.title LIKE $pattern ESCAPE '\\' OR v.bvid LIKE $pattern ESCAPE '\\' OR v.partition_name LIKE $pattern ESCAPE '\\' " +
            "ORDER BY v.view_at DESC, v.id DESC LIMIT $limit OFFSET $offset;";
        command.Parameters.AddWithValue("$term", term);
        command.Parameters.AddWithValue("$pattern", pattern);
        command.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 2000));
        command.Parameters.AddWithValue("$offset", Math.Max(0, offset));
        var rows = new List<VideoListRow>();
        using SqliteDataReader reader = command.ExecuteReader();
        while (reader.Read())
        {
            rows.Add(new VideoListRow(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetInt64(4),
                reader.IsDBNull(5) ? null : reader.GetString(5),
                reader.IsDBNull(6) ? null : reader.GetString(6),
                reader.IsDBNull(7) ? null : reader.GetString(7),
                reader.IsDBNull(8) ? null : LabelOriginExtensions.ParseStorageValue(reader.GetString(8)),
                reader.IsDBNull(9) ? null : reader.GetDouble(9),
                reader.IsDBNull(10) ? null : reader.GetString(10)));
        }

        reader.Close();
        Dictionary<long, List<string>> tags = LoadTags(connection, rows.Select(row => row.Id).ToArray());
        return rows
            .Select(row => row with { Tags = tags.TryGetValue(row.Id, out List<string>? list) ? list : [] })
            .ToArray();
    }

    public IReadOnlyList<VideoListRow> GetVideoRowsByIds(IReadOnlyList<long> ids)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        using SqliteConnection connection = OpenConnection();
        using SqliteCommand command = connection.CreateCommand();
        var parameterNames = new List<string>(ids.Count);
        for (int index = 0; index < ids.Count; index++)
        {
            string name = "$id" + index;
            parameterNames.Add(name);
            command.Parameters.AddWithValue(name, ids[index]);
        }

        command.CommandText =
            "SELECT v.id, v.bvid, v.title, v.partition_name, v.view_at, v.author_name, c.id, c.name, l.origin, l.score, v.cover_url " +
            "FROM videos v LEFT JOIN labels l ON l.video_id = v.id LEFT JOIN categories c ON c.id = l.category_id " +
            $"WHERE v.id IN ({string.Join(",", parameterNames)});";
        var byId = new Dictionary<long, VideoListRow>();
        using SqliteDataReader reader = command.ExecuteReader();
        while (reader.Read())
        {
            var row = new VideoListRow(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetInt64(4),
                reader.IsDBNull(5) ? null : reader.GetString(5),
                reader.IsDBNull(6) ? null : reader.GetString(6),
                reader.IsDBNull(7) ? null : reader.GetString(7),
                reader.IsDBNull(8) ? null : LabelOriginExtensions.ParseStorageValue(reader.GetString(8)),
                reader.IsDBNull(9) ? null : reader.GetDouble(9),
                reader.IsDBNull(10) ? null : reader.GetString(10));
            byId[row.Id] = row;
        }

        reader.Close();
        Dictionary<long, List<string>> tags = LoadTags(connection, byId.Keys.ToArray());
        return ids.Where(byId.ContainsKey)
            .Select(id => byId[id] with { Tags = tags.TryGetValue(id, out List<string>? list) ? list : [] })
            .ToArray();
    }

    public IReadOnlyList<VideoRecord> GetAllVideosWithTags()
    {
        using SqliteConnection connection = OpenConnection();
        var tags = new Dictionary<long, List<string>>();
        using (SqliteCommand tagCommand = connection.CreateCommand())
        {
            tagCommand.CommandText = "SELECT video_id, tag FROM video_tags ORDER BY video_id, position;";
            using SqliteDataReader reader = tagCommand.ExecuteReader();
            while (reader.Read())
            {
                long id = reader.GetInt64(0);
                if (!tags.TryGetValue(id, out List<string>? list))
                {
                    list = [];
                    tags[id] = list;
                }

                list.Add(reader.GetString(1));
            }
        }

        var result = new List<VideoRecord>();
        using SqliteCommand videoCommand = connection.CreateCommand();
        videoCommand.CommandText = "SELECT id, bvid, title, partition_name, cover_url, view_at, author_name FROM videos ORDER BY id;";
        using SqliteDataReader videoReader = videoCommand.ExecuteReader();
        while (videoReader.Read())
        {
            long id = videoReader.GetInt64(0);
            result.Add(new VideoRecord(
                id,
                videoReader.GetString(1),
                videoReader.GetString(2),
                videoReader.GetString(3),
                videoReader.IsDBNull(4) ? null : videoReader.GetString(4),
                tags.TryGetValue(id, out List<string>? list) ? list : [],
                videoReader.GetInt64(5),
                videoReader.IsDBNull(6) ? null : videoReader.GetString(6)));
        }

        return result;
    }

    public VideoRecord? GetVideoByBvid(string bvid)
    {
        using SqliteConnection connection = OpenConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT id, bvid, title, partition_name, cover_url, view_at, author_name FROM videos WHERE bvid = $bvid;";
        command.Parameters.AddWithValue("$bvid", bvid.Trim());
        long id;
        VideoRecord record;
        using (SqliteDataReader reader = command.ExecuteReader())
        {
            if (!reader.Read())
            {
                return null;
            }

            id = reader.GetInt64(0);
            record = new VideoRecord(
                id,
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetString(4),
                [],
                reader.GetInt64(5),
                reader.IsDBNull(6) ? null : reader.GetString(6));
        }

        using SqliteCommand tags = connection.CreateCommand();
        tags.CommandText = "SELECT tag FROM video_tags WHERE video_id = $id ORDER BY position;";
        tags.Parameters.AddWithValue("$id", id);
        var list = new List<string>();
        using SqliteDataReader tagReader = tags.ExecuteReader();
        while (tagReader.Read())
        {
            list.Add(tagReader.GetString(0));
        }

        return record with { Tags = list };
    }

    public IReadOnlyList<StoredEmbedding> GetEmbeddings(string modelId)
    {
        using SqliteConnection connection = OpenConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT video_id, model_id, dimension, text_hash, vector FROM embeddings WHERE model_id = $model;";
        command.Parameters.AddWithValue("$model", modelId);
        var result = new List<StoredEmbedding>();
        using SqliteDataReader reader = command.ExecuteReader();
        while (reader.Read())
        {
            result.Add(new StoredEmbedding(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.GetInt32(2),
                reader.GetString(3),
                VectorBlob.Deserialize((byte[])reader[4])));
        }

        return result;
    }

    public IReadOnlyList<StoredEmbedding> GetEmbeddingsForVideo(long videoId)
    {
        using SqliteConnection connection = OpenConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            "SELECT video_id, model_id, dimension, text_hash, vector FROM embeddings WHERE video_id = $video ORDER BY created_at DESC;";
        command.Parameters.AddWithValue("$video", videoId);
        var result = new List<StoredEmbedding>();
        using SqliteDataReader reader = command.ExecuteReader();
        while (reader.Read())
        {
            result.Add(new StoredEmbedding(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.GetInt32(2),
                reader.GetString(3),
                VectorBlob.Deserialize((byte[])reader[4])));
        }

        return result;
    }

    public void UpsertEmbeddings(IReadOnlyList<StoredEmbedding> embeddings)
    {
        if (embeddings.Count == 0)
        {
            return;
        }

        using SqliteConnection connection = OpenConnection();
        using SqliteTransaction transaction = connection.BeginTransaction();
        using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            "INSERT INTO embeddings(video_id, model_id, dimension, text_hash, vector, created_at) " +
            "VALUES ($video, $model, $dimension, $hash, $vector, $now) " +
            "ON CONFLICT(video_id, model_id) DO UPDATE SET dimension = excluded.dimension, text_hash = excluded.text_hash, " +
            "vector = excluded.vector, created_at = excluded.created_at;";
        foreach (StoredEmbedding embedding in embeddings)
        {
            command.Parameters.Clear();
            command.Parameters.AddWithValue("$video", embedding.VideoId);
            command.Parameters.AddWithValue("$model", embedding.ModelId);
            command.Parameters.AddWithValue("$dimension", embedding.Dimension);
            command.Parameters.AddWithValue("$hash", embedding.TextHash);
            command.Parameters.AddWithValue("$vector", VectorBlob.Serialize(embedding.Vector));
            command.Parameters.AddWithValue("$now", Now());
            command.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    public int SetAutomaticLabel(long videoId, string categoryId, LabelOrigin origin, double? score, string? sourceRef = null)
    {
        if (origin is LabelOrigin.Manual or LabelOrigin.Llm)
        {
            throw new ArgumentException("自动标签只能使用 zero_shot、model 或 similarity 来源。", nameof(origin));
        }

        using SqliteConnection connection = OpenConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            "INSERT INTO labels(video_id, category_id, origin, score, source_ref, updated_at) " +
            "VALUES ($video, $category, $origin, $score, $sourceRef, $now) " +
            "ON CONFLICT(video_id) DO UPDATE SET category_id = excluded.category_id, origin = excluded.origin, " +
            "score = excluded.score, source_ref = excluded.source_ref, updated_at = excluded.updated_at " +
            "WHERE labels.origin IN ('zero_shot', 'model', 'similarity');";
        command.Parameters.AddWithValue("$video", videoId);
        command.Parameters.AddWithValue("$category", categoryId);
        command.Parameters.AddWithValue("$origin", origin.ToStorageValue());
        command.Parameters.AddWithValue("$score", (object?)score ?? DBNull.Value);
        command.Parameters.AddWithValue("$sourceRef", (object?)sourceRef ?? DBNull.Value);
        command.Parameters.AddWithValue("$now", Now());
        return command.ExecuteNonQuery();
    }

    public void SetManualLabel(long videoId, string categoryId, double? score = null, string? sourceRef = null)
    {
        using SqliteConnection connection = OpenConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            "INSERT INTO labels(video_id, category_id, origin, score, source_ref, updated_at) " +
            "VALUES ($video, $category, 'manual', $score, $sourceRef, $now) " +
            "ON CONFLICT(video_id) DO UPDATE SET category_id = excluded.category_id, origin = 'manual', " +
            "score = excluded.score, source_ref = excluded.source_ref, updated_at = excluded.updated_at;";
        command.Parameters.AddWithValue("$video", videoId);
        command.Parameters.AddWithValue("$category", categoryId);
        command.Parameters.AddWithValue("$score", (object?)score ?? DBNull.Value);
        command.Parameters.AddWithValue("$sourceRef", (object?)sourceRef ?? DBNull.Value);
        command.Parameters.AddWithValue("$now", Now());
        command.ExecuteNonQuery();
    }

    public IReadOnlyDictionary<long, VideoLabelRow> GetLabels()
    {
        using SqliteConnection connection = OpenConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT video_id, category_id, origin, score, source_ref FROM labels;";
        var result = new Dictionary<long, VideoLabelRow>();
        using SqliteDataReader reader = command.ExecuteReader();
        while (reader.Read())
        {
            var row = new VideoLabelRow(
                reader.GetInt64(0),
                reader.GetString(1),
                LabelOriginExtensions.ParseStorageValue(reader.GetString(2)),
                reader.IsDBNull(3) ? null : reader.GetDouble(3),
                reader.IsDBNull(4) ? null : reader.GetString(4));
            result[row.VideoId] = row;
        }

        return result;
    }

    public string? GetLlmCacheEntry(string cacheKey)
    {
        using SqliteConnection connection = OpenConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT category_id FROM llm_cache WHERE cache_key = $key;";
        command.Parameters.AddWithValue("$key", cacheKey);
        return command.ExecuteScalar() as string;
    }

    public void UpsertLlmCache(string cacheKey, long videoId, string categoryId, string model, string promptHash)
    {
        using SqliteConnection connection = OpenConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            "INSERT INTO llm_cache(cache_key, video_id, category_id, model, prompt_hash, created_at) " +
            "VALUES ($key, $video, $category, $model, $promptHash, $now) " +
            "ON CONFLICT(cache_key) DO UPDATE SET category_id = excluded.category_id, model = excluded.model, " +
            "prompt_hash = excluded.prompt_hash, created_at = excluded.created_at;";
        command.Parameters.AddWithValue("$key", cacheKey);
        command.Parameters.AddWithValue("$video", videoId);
        command.Parameters.AddWithValue("$category", categoryId);
        command.Parameters.AddWithValue("$model", model);
        command.Parameters.AddWithValue("$promptHash", promptHash);
        command.Parameters.AddWithValue("$now", Now());
        command.ExecuteNonQuery();
    }

    public int SetLlmLabel(long videoId, string categoryId, string sourceRef)
    {
        using SqliteConnection connection = OpenConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            "INSERT INTO labels(video_id, category_id, origin, score, source_ref, updated_at) " +
            "VALUES ($video, $category, 'llm', NULL, $sourceRef, $now) " +
            "ON CONFLICT(video_id) DO UPDATE SET category_id = excluded.category_id, origin = 'llm', " +
            "score = NULL, source_ref = excluded.source_ref, updated_at = excluded.updated_at " +
            "WHERE labels.origin != 'manual';";
        command.Parameters.AddWithValue("$video", videoId);
        command.Parameters.AddWithValue("$category", categoryId);
        command.Parameters.AddWithValue("$sourceRef", sourceRef);
        command.Parameters.AddWithValue("$now", Now());
        return command.ExecuteNonQuery();
    }

    public IReadOnlyList<TrainingExample> GetTrainingExamples(string embeddingModelId)
    {
        using SqliteConnection connection = OpenConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            "SELECT v.id, l.category_id, c.name, e.vector FROM labels l " +
            "JOIN videos v ON v.id = l.video_id " +
            "JOIN categories c ON c.id = l.category_id " +
            "JOIN embeddings e ON e.video_id = v.id AND e.model_id = $model " +
            "WHERE l.origin IN ('manual', 'llm') AND c.archived_at IS NULL ORDER BY v.id;";
        command.Parameters.AddWithValue("$model", embeddingModelId);
        var result = new List<TrainingExample>();
        using SqliteDataReader reader = command.ExecuteReader();
        while (reader.Read())
        {
            result.Add(new TrainingExample(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.GetString(2),
                VectorBlob.Deserialize((byte[])reader[3])));
        }

        return result;
    }

    public long AddModelArtifact(
        string version,
        string artifactPath,
        string embeddingModelId,
        string categorySetHash,
        double accuracy,
        double macroF1,
        int sampleCount,
        int categoryCount,
        string artifactHash,
        string datasetHash,
        string metricsJson)
    {
        using SqliteConnection connection = OpenConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            "INSERT INTO model_artifacts(version, artifact_path, embedding_model_id, category_set_hash, trained_at, " +
            "accuracy, macro_f1, sample_count, category_count, artifact_hash, dataset_hash, metrics_json, active) " +
            "VALUES ($version, $path, $model, $categoryHash, $now, $accuracy, $macro, $samples, $categories, " +
            "$artifactHash, $datasetHash, $metrics, 0); SELECT last_insert_rowid();";
        command.Parameters.AddWithValue("$version", version);
        command.Parameters.AddWithValue("$path", artifactPath);
        command.Parameters.AddWithValue("$model", embeddingModelId);
        command.Parameters.AddWithValue("$categoryHash", categorySetHash);
        command.Parameters.AddWithValue("$now", Now());
        command.Parameters.AddWithValue("$accuracy", accuracy);
        command.Parameters.AddWithValue("$macro", macroF1);
        command.Parameters.AddWithValue("$samples", sampleCount);
        command.Parameters.AddWithValue("$categories", categoryCount);
        command.Parameters.AddWithValue("$artifactHash", artifactHash);
        command.Parameters.AddWithValue("$datasetHash", datasetHash);
        command.Parameters.AddWithValue("$metrics", metricsJson);
        return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    public void SetActiveModelArtifact(long id)
    {
        using SqliteConnection connection = OpenConnection();
        using SqliteTransaction transaction = connection.BeginTransaction();
        using SqliteCommand clear = connection.CreateCommand();
        clear.Transaction = transaction;
        clear.CommandText = "UPDATE model_artifacts SET active = 0 WHERE active = 1;";
        clear.ExecuteNonQuery();
        using SqliteCommand activate = connection.CreateCommand();
        activate.Transaction = transaction;
        activate.CommandText = "UPDATE model_artifacts SET active = 1 WHERE id = $id;";
        activate.Parameters.AddWithValue("$id", id);
        activate.ExecuteNonQuery();
        transaction.Commit();
    }

    public ModelArtifactRow? GetActiveModelArtifact()
    {
        using SqliteConnection connection = OpenConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            "SELECT id, version, artifact_path, embedding_model_id, category_set_hash, trained_at, accuracy, macro_f1, " +
            "sample_count, category_count, artifact_hash, dataset_hash, metrics_json, active " +
            "FROM model_artifacts WHERE active = 1 ORDER BY trained_at DESC, id DESC LIMIT 1;";
        using SqliteDataReader reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }

        return new ModelArtifactRow(
            reader.GetInt64(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetString(3),
            reader.GetString(4),
            reader.GetString(5),
            reader.GetDouble(6),
            reader.GetDouble(7),
            reader.GetInt32(8),
            reader.GetInt32(9),
            reader.GetString(10),
            reader.GetString(11),
            reader.IsDBNull(12) ? null : reader.GetString(12),
            reader.GetInt32(13) == 1);
    }

    public LibraryStats GetStats(string modelId)
    {
        using SqliteConnection connection = OpenConnection();
        int videoCount = ScalarInt(connection, "SELECT COUNT(*) FROM videos;");
        int labeledCount = ScalarInt(connection, "SELECT COUNT(*) FROM labels;");
        int embeddedCount;
        using (SqliteCommand embeddings = connection.CreateCommand())
        {
            embeddings.CommandText = "SELECT COUNT(*) FROM embeddings WHERE model_id = $model;";
            embeddings.Parameters.AddWithValue("$model", modelId);
            embeddedCount = Convert.ToInt32(embeddings.ExecuteScalar(), CultureInfo.InvariantCulture);
        }

        int categoryCount = ScalarInt(connection, "SELECT COUNT(*) FROM categories WHERE archived_at IS NULL;");
        double averageScore = 0;
        using (SqliteCommand score = connection.CreateCommand())
        {
            score.CommandText = "SELECT COALESCE(AVG(score), 0) FROM labels WHERE score IS NOT NULL;";
            averageScore = Convert.ToDouble(score.ExecuteScalar(), CultureInfo.InvariantCulture);
        }

        return new LibraryStats(
            videoCount,
            embeddedCount,
            labeledCount,
            categoryCount,
            averageScore,
            GetCategoriesDistribution(connection, labeledCount),
            GetOriginDistribution(connection, labeledCount),
            GetMonthDistribution(connection, videoCount));
    }

    public string? GetSetting(string key)
    {
        using SqliteConnection connection = OpenConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT value FROM settings WHERE key = $key;";
        command.Parameters.AddWithValue("$key", key);
        return command.ExecuteScalar() as string;
    }

    public void SetSetting(string key, string value)
    {
        using SqliteConnection connection = OpenConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            "INSERT INTO settings(key, value) VALUES ($key, $value) " +
            "ON CONFLICT(key) DO UPDATE SET value = excluded.value;";
        command.Parameters.AddWithValue("$key", key);
        command.Parameters.AddWithValue("$value", value);
        command.ExecuteNonQuery();
    }

    private SqliteConnection OpenConnection()
    {
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = _databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared,
        };
        var connection = new SqliteConnection(builder.ToString());
        connection.Open();
        using SqliteCommand foreignKeys = connection.CreateCommand();
        foreignKeys.CommandText = "PRAGMA foreign_keys=ON;";
        foreignKeys.ExecuteNonQuery();
        return connection;
    }

    private void SeedCategoriesIfEmpty(SqliteConnection connection)
    {
        if (ScalarInt(connection, "SELECT COUNT(*) FROM categories;") != 0)
        {
            return;
        }

        using SqliteTransaction transaction = connection.BeginTransaction();
        using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            "INSERT INTO categories(id, name, description, color_hex, sort_order, is_system, created_at, updated_at) " +
            "VALUES ($id, $name, $description, $color, $sort, $system, $now, $now);";
        foreach (CategoryDefinition category in StarterCategories.All)
        {
            command.Parameters.Clear();
            command.Parameters.AddWithValue("$id", category.Id);
            command.Parameters.AddWithValue("$name", category.Name);
            command.Parameters.AddWithValue("$description", category.Description);
            command.Parameters.AddWithValue("$color", category.ColorHex);
            command.Parameters.AddWithValue("$sort", category.SortOrder);
            command.Parameters.AddWithValue("$system", category.IsSystem ? 1 : 0);
            command.Parameters.AddWithValue("$now", Now());
            command.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    private static string ValidateCategory(string name, string description, string colorHex)
    {
        string normalizedName = (name ?? string.Empty).Trim();
        if (normalizedName.Length == 0 || normalizedName.Length > 24)
        {
            throw new InvalidOperationException("类别名称长度必须在 1 到 24 个字符之间。");
        }

        if (normalizedName.IndexOfAny(['\r', '\n', '、', '|']) >= 0)
        {
            throw new InvalidOperationException("类别名称不能包含换行、顿号或竖线。");
        }

        if ((description ?? string.Empty).Trim().Length > 500)
        {
            throw new InvalidOperationException("类别描述不能超过 500 个字符。");
        }

        if (!ColorRegex.IsMatch((colorHex ?? string.Empty).Trim()))
        {
            throw new InvalidOperationException("颜色必须使用 #RRGGBB 格式。");
        }

        return normalizedName;
    }

    private static bool CategoryExists(SqliteConnection connection, SqliteTransaction transaction, string id)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT 1 FROM categories WHERE id = $id AND archived_at IS NULL;";
        command.Parameters.AddWithValue("$id", id);
        return command.ExecuteScalar() is not null;
    }

    private static Dictionary<long, List<string>> LoadTags(SqliteConnection connection, IReadOnlyCollection<long> videoIds)
    {
        var result = new Dictionary<long, List<string>>();
        foreach (long[] chunk in videoIds.Chunk(400))
        {
            using SqliteCommand command = connection.CreateCommand();
            var parameterNames = new List<string>(chunk.Length);
            for (int index = 0; index < chunk.Length; index++)
            {
                string name = "$video" + index;
                parameterNames.Add(name);
                command.Parameters.AddWithValue(name, chunk[index]);
            }

            command.CommandText =
                $"SELECT video_id, tag FROM video_tags WHERE video_id IN ({string.Join(",", parameterNames)}) " +
                "ORDER BY video_id, position;";
            using SqliteDataReader reader = command.ExecuteReader();
            while (reader.Read())
            {
                long id = reader.GetInt64(0);
                if (!result.TryGetValue(id, out List<string>? list))
                {
                    list = [];
                    result[id] = list;
                }

                list.Add(reader.GetString(1));
            }
        }

        return result;
    }

    private static CategoryDefinition ReadCategory(SqliteDataReader reader) =>
        new(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetString(3),
            reader.GetInt32(4),
            reader.GetInt32(5) == 1);

    private static int ScalarInt(SqliteConnection connection, string sql)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private static IReadOnlyList<DistributionItem> GetCategoriesDistribution(SqliteConnection connection, int totalLabeled)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            "SELECT c.name, COUNT(l.video_id) AS amount FROM categories c " +
            "LEFT JOIN labels l ON l.category_id = c.id GROUP BY c.id ORDER BY amount DESC, c.sort_order, c.name;";
        var result = new List<DistributionItem>();
        using SqliteDataReader reader = command.ExecuteReader();
        while (reader.Read())
        {
            int count = reader.GetInt32(1);
            result.Add(new DistributionItem(reader.GetString(0), count, totalLabeled == 0 ? 0 : (double)count / totalLabeled));
        }

        return result;
    }

    private static IReadOnlyList<DistributionItem> GetOriginDistribution(SqliteConnection connection, int totalLabeled)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT origin, COUNT(*) AS amount FROM labels GROUP BY origin ORDER BY amount DESC, origin;";
        var result = new List<DistributionItem>();
        using SqliteDataReader reader = command.ExecuteReader();
        while (reader.Read())
        {
            int count = reader.GetInt32(1);
            LabelOrigin origin = LabelOriginExtensions.ParseStorageValue(reader.GetString(0));
            result.Add(new DistributionItem(origin.ToDisplayName(), count, totalLabeled == 0 ? 0 : (double)count / totalLabeled));
        }

        return result;
    }

    private static IReadOnlyList<DistributionItem> GetMonthDistribution(SqliteConnection connection, int totalVideos)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            "SELECT strftime('%Y-%m', view_at, 'unixepoch', 'localtime') AS month, COUNT(*) AS amount " +
            "FROM videos WHERE view_at > 0 GROUP BY month HAVING month IS NOT NULL ORDER BY month;";
        var result = new List<DistributionItem>();
        using SqliteDataReader reader = command.ExecuteReader();
        while (reader.Read())
        {
            int count = reader.GetInt32(1);
            result.Add(new DistributionItem(reader.GetString(0), count, totalVideos == 0 ? 0 : (double)count / totalVideos));
        }

        return result;
    }

    private static string Now() => DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);

    private const string SchemaV1 = """
        CREATE TABLE schema_migrations(version INTEGER PRIMARY KEY, applied_at TEXT NOT NULL);
        CREATE TABLE categories(
            id TEXT PRIMARY KEY,
            name TEXT NOT NULL COLLATE NOCASE UNIQUE,
            description TEXT NOT NULL DEFAULT '',
            color_hex TEXT NOT NULL,
            sort_order INTEGER NOT NULL,
            is_system INTEGER NOT NULL DEFAULT 0,
            created_at TEXT NOT NULL,
            updated_at TEXT NOT NULL,
            archived_at TEXT NULL
        );
        CREATE TABLE videos(
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            bvid TEXT NOT NULL UNIQUE,
            title TEXT NOT NULL DEFAULT '',
            partition_name TEXT NOT NULL DEFAULT '',
            cover_url TEXT NULL,
            view_at INTEGER NOT NULL DEFAULT 0,
            author_name TEXT NULL,
            source_file TEXT NULL,
            imported_at TEXT NOT NULL
        );
        CREATE TABLE video_tags(
            video_id INTEGER NOT NULL REFERENCES videos(id) ON DELETE CASCADE,
            position INTEGER NOT NULL,
            tag TEXT NOT NULL,
            PRIMARY KEY(video_id, position)
        );
        CREATE TABLE embeddings(
            video_id INTEGER NOT NULL REFERENCES videos(id) ON DELETE CASCADE,
            model_id TEXT NOT NULL,
            dimension INTEGER NOT NULL,
            text_hash TEXT NOT NULL,
            vector BLOB NOT NULL,
            created_at TEXT NOT NULL,
            PRIMARY KEY(video_id, model_id)
        );
        CREATE TABLE labels(
            video_id INTEGER PRIMARY KEY REFERENCES videos(id) ON DELETE CASCADE,
            category_id TEXT NOT NULL REFERENCES categories(id),
            origin TEXT NOT NULL CHECK(origin IN ('manual','llm','zero_shot','model','similarity')),
            score REAL NULL,
            source_ref TEXT NULL,
            updated_at TEXT NOT NULL
        );
        CREATE TABLE settings(
            key TEXT PRIMARY KEY,
            value TEXT NOT NULL
        );
        CREATE INDEX idx_video_tags_video ON video_tags(video_id);
        CREATE INDEX idx_embeddings_model ON embeddings(model_id);
        CREATE INDEX idx_labels_category ON labels(category_id);
        CREATE INDEX idx_videos_view_at ON videos(view_at DESC);
        """;

    private const string MigrationV2 = """
        CREATE TABLE llm_cache(
            cache_key TEXT PRIMARY KEY,
            video_id INTEGER NOT NULL REFERENCES videos(id) ON DELETE CASCADE,
            category_id TEXT NOT NULL REFERENCES categories(id),
            model TEXT NOT NULL,
            prompt_hash TEXT NOT NULL,
            created_at TEXT NOT NULL
        );
        CREATE TABLE model_artifacts(
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            version TEXT NOT NULL UNIQUE,
            artifact_path TEXT NOT NULL,
            embedding_model_id TEXT NOT NULL,
            category_set_hash TEXT NOT NULL,
            trained_at TEXT NOT NULL,
            accuracy REAL NOT NULL,
            macro_f1 REAL NOT NULL,
            sample_count INTEGER NOT NULL,
            category_count INTEGER NOT NULL,
            artifact_hash TEXT NOT NULL,
            dataset_hash TEXT NOT NULL,
            metrics_json TEXT NULL,
            active INTEGER NOT NULL DEFAULT 0
        );
        """;
}
