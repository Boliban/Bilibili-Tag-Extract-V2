namespace BilibiliTagExtract.Infrastructure.Storage;

/// <summary>
/// 计算并选择 V2 的本地数据位置。GetDataDirectory 只解析路径；
/// GetWritableDataDirectory 会验证或创建第一个可写目录。两者都不写入 V1 目录。
/// </summary>
public static class AppPaths
{
    public const string AppDirectoryName = "BilibiliTagExtractV2";
    public const string DataDirectoryEnvironmentVariable = "BILITAGE_V2_DATA_DIR";

    public static string GetDataDirectory()
    {
        string? overrideDirectory = Environment.GetEnvironmentVariable(DataDirectoryEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(overrideDirectory))
        {
            return Path.GetFullPath(overrideDirectory.Trim());
        }

        return Path.Combine(GetDefaultBaseDirectory(), AppDirectoryName);
    }

    /// <summary>
    /// Returns the first writable data directory. An explicit environment override is used
    /// as-is and never silently redirected; otherwise the local app-data directory is tried,
    /// followed by roaming app data, Documents, and a data folder next to the executable.
    /// </summary>
    public static string GetWritableDataDirectory()
    {
        string? overrideDirectory = Environment.GetEnvironmentVariable(DataDirectoryEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(overrideDirectory))
        {
            string requested = Path.GetFullPath(overrideDirectory.Trim());
            try
            {
                EnsureWritableDirectory(requested);
                return requested;
            }
            catch (Exception exception)
            {
                throw new IOException(
                    $"无法使用由 {DataDirectoryEnvironmentVariable} 指定的数据目录“{requested}”：{exception.Message}",
                    exception);
            }
        }

        var failures = new List<string>();
        foreach (string candidate in GetWritableDataDirectoryCandidates())
        {
            try
            {
                EnsureWritableDirectory(candidate);
                return candidate;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                failures.Add($"{candidate}（{exception.Message}）");
            }
        }

        throw new IOException(
            "无法找到可写的数据目录。已尝试：\n - " + string.Join("\n - ", failures) +
            $"\n请设置环境变量 {DataDirectoryEnvironmentVariable} 指向可写目录。");
    }

    public static IReadOnlyList<string> GetWritableDataDirectoryCandidates()
    {
        var candidates = new List<string>();
        AddCandidate(candidates, GetDataDirectory());
        string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (!string.IsNullOrWhiteSpace(roaming))
        {
            AddCandidate(candidates, Path.Combine(roaming, AppDirectoryName));
        }

        string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (!string.IsNullOrWhiteSpace(documents))
        {
            AddCandidate(candidates, Path.Combine(documents, AppDirectoryName));
        }

        AddCandidate(candidates, Path.Combine(AppContext.BaseDirectory, "data"));
        AddCandidate(candidates, Path.Combine(Environment.CurrentDirectory, "data"));
        return candidates;
    }

    public static string DatabasePath => Path.Combine(GetDataDirectory(), "bilitage.db");

    public static string ModelsDirectory => Path.Combine(GetDataDirectory(), "models");

    public static string CacheDirectory => Path.Combine(GetDataDirectory(), "cache");

    public static string LogsDirectory => Path.Combine(GetDataDirectory(), "logs");

    public static string BackupsDirectory => Path.Combine(GetDataDirectory(), "backups");

    private static string GetDefaultBaseDirectory()
    {
        if (OperatingSystem.IsMacOS())
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support");
        }

        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(localAppData))
        {
            return localAppData;
        }

        return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    }

    private static void AddCandidate(List<string> candidates, string path)
    {
        string fullPath = Path.GetFullPath(path);
        if (!candidates.Contains(fullPath, StringComparer.OrdinalIgnoreCase))
        {
            candidates.Add(fullPath);
        }
    }

    private static void EnsureWritableDirectory(string directory)
    {
        Directory.CreateDirectory(directory);
        string probe = Path.Combine(directory, ".bilitage-write-probe-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
            }
        }
        finally
        {
            if (File.Exists(probe))
            {
                File.Delete(probe);
            }
        }
    }
}
