using BilibiliTagExtract.Infrastructure.Storage;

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
