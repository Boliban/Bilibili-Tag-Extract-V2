using BilibiliTagExtract.Infrastructure.Storage;
using BilibiliTagExtract.Infrastructure.Embeddings;

namespace BilibiliTagExtract.Tests;

[CollectionDefinition("ProcessEnvironment", DisableParallelization = true)]
public sealed class ProcessEnvironmentCollection;

[Collection("ProcessEnvironment")]
public sealed class AppPathsTests
{
    [Fact]
    public void Explicit_override_is_used_as_data_directory()
    {
        string overrideDirectory = Path.Combine(Path.GetTempPath(), "bilitage-tests", Guid.NewGuid().ToString("N"));
        RunWithOverride(overrideDirectory, () =>
        {
            Assert.Equal(Path.GetFullPath(overrideDirectory), AppPaths.GetDataDirectory());
        });
    }

    [Fact]
    public void Derived_paths_live_under_the_same_data_directory()
    {
        string overrideDirectory = Path.Combine(Path.GetTempPath(), "bilitage-tests", Guid.NewGuid().ToString("N"));
        RunWithOverride(overrideDirectory, () =>
        {
            string root = Path.GetFullPath(overrideDirectory);

            Assert.Equal(Path.Combine(root, "bilitage.db"), AppPaths.DatabasePath);
            Assert.Equal(Path.Combine(root, "models"), AppPaths.ModelsDirectory);
            Assert.Equal(Path.Combine(root, "cache"), AppPaths.CacheDirectory);
            Assert.Equal(Path.Combine(root, "logs"), AppPaths.LogsDirectory);
            Assert.Equal(Path.Combine(root, "backups"), AppPaths.BackupsDirectory);
        });
    }

    [Fact]
    public void Blank_override_falls_back_to_an_application_owned_directory()
    {
        RunWithOverride("  ", () =>
        {
            string dataDirectory = AppPaths.GetDataDirectory();

            Assert.True(Path.IsPathRooted(dataDirectory));
            Assert.EndsWith(Path.DirectorySeparatorChar + AppPaths.AppDirectoryName, dataDirectory);
        });
    }

    [Fact]
    public void Writable_data_directory_uses_explicit_override_and_creates_it()
    {
        using TestDataDirectory directory = new();
        string desired = Path.Combine(directory.Path, "fresh-data");
        RunWithOverride(desired, () =>
        {
            string actual = AppPaths.GetWritableDataDirectory();

            Assert.Equal(Path.GetFullPath(desired), actual);
            Assert.True(Directory.Exists(actual));
            Assert.Empty(Directory.EnumerateFiles(actual, ".bilitage-write-probe-*"));
        });
    }

    [Fact]
    public void Embedding_default_directory_follows_the_selected_data_directory()
    {
        using TestDataDirectory directory = new();

        Assert.Equal(
            Path.Combine(Path.GetFullPath(directory.Path), "models", EmbeddingModelLocator.DefaultFolderName),
            EmbeddingModelLocator.GetDefaultDirectory(directory.Path));
    }

    private static void RunWithOverride(string value, Action assertion)
    {
        string? previous = Environment.GetEnvironmentVariable(AppPaths.DataDirectoryEnvironmentVariable);
        try
        {
            Environment.SetEnvironmentVariable(AppPaths.DataDirectoryEnvironmentVariable, value);
            assertion();
        }
        finally
        {
            Environment.SetEnvironmentVariable(AppPaths.DataDirectoryEnvironmentVariable, previous);
        }
    }
}
