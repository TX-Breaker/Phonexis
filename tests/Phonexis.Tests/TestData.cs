using System.Runtime.CompilerServices;
using Phonexis.Services;

namespace Phonexis.Tests;

/// <summary>Points AppPaths at a throwaway folder before any test runs: the suite never touches the real settings, keys or session.</summary>
public static class TestData
{
    [ModuleInitializer]
    public static void Isolate()
    {
        var root = Path.Combine(Path.GetTempPath(), "phonexis-tests", "data-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable("PHONEXIS_DATA_DIR", root);
        AppPaths.EnsureDirectories();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => { try { Directory.Delete(root, recursive: true); } catch { /* temp folder */ } };
    }

    /// <summary>Empty data folder for tests that use the real services.</summary>
    public static void Reset()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach (var f in Directory.GetFiles(AppPaths.Root)) File.Delete(f);
        if (Directory.Exists(SessionService.BackupFolder)) Directory.Delete(SessionService.BackupFolder, recursive: true);
    }
}

/// <summary>Tests sharing the data folder run one after the other.</summary>
[CollectionDefinition("data", DisableParallelization = true)]
public class DataCollection { }
