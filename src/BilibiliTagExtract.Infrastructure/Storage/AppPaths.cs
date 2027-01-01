namespace BilibiliTagExtract.Infrastructure.Storage;

/// <summary>
/// 计算 V2 的本地数据位置。这里只解析路径，不创建文件或目录。
/// 默认写入应用自己的数据目录，不写入 V1 目录。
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
}
