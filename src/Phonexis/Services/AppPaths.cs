using System.IO;

namespace Phonexis.Services;

/// <summary>Central definition of all on-disk locations used by the app.</summary>
public static class AppPaths
{
    /// <summary>
    /// PHONEXIS_DATA_DIR points the app at a separate data folder (demos, tests, portable use)
    /// so the user's own settings, keys and session are never touched.
    /// </summary>
    public static string Root { get; } =
        Environment.GetEnvironmentVariable("PHONEXIS_DATA_DIR") is { Length: > 0 } custom
            ? Path.GetFullPath(custom)
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Phonexis", "V3");

    public static bool UsesCustomRoot => Environment.GetEnvironmentVariable("PHONEXIS_DATA_DIR") is { Length: > 0 };

    /// <summary>Where Phonexis V2 (and V3 up to 3.0.0) kept its data.</summary>
    public static string LegacyV2Root => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Phonexis", "V2");

    public const string MigrationMarker = "migrated-from-v2.txt";

    private static readonly string[] MigratedFiles =
        { "settings.json", "session.json", "keys.bin", "cache.db", "cache.db-wal", "cache.db-shm" };

    /// <summary>
    /// One-time copy of the V2 data into a new V3 folder. Copies, never moves: V2 keeps working on its own
    /// folder. Runs only while the V3 folder has no settings and no marker; never overwrites a file.
    /// A file that cannot be read (V2 open and holding it) is skipped; the app recreates what is missing.
    /// </summary>
    /// <returns>The names of the files copied; empty when there was nothing to do.</returns>
    public static IReadOnlyList<string> MigrateFromV2(string v2Root, string v3Root)
    {
        if (!Directory.Exists(v2Root)) return Array.Empty<string>();
        if (File.Exists(Path.Combine(v3Root, "settings.json")) || File.Exists(Path.Combine(v3Root, MigrationMarker)))
            return Array.Empty<string>();

        Directory.CreateDirectory(v3Root);
        var copied = new List<string>();
        foreach (var name in MigratedFiles)
        {
            var source = Path.Combine(v2Root, name);
            var target = Path.Combine(v3Root, name);
            if (!File.Exists(source) || File.Exists(target)) continue;
            try
            {
                File.Copy(source, target);
                copied.Add(name);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        File.WriteAllText(Path.Combine(v3Root, MigrationMarker),
            $"Copied from {v2Root} on {DateTime.Now:yyyy-MM-dd HH:mm:ss}: {(copied.Count > 0 ? string.Join(", ", copied) : "nothing")}{Environment.NewLine}");
        return copied;
    }

    public static string SettingsFile => Path.Combine(Root, "settings.json");
    public static string SessionFile => Path.Combine(Root, "session.json");
    public static string DatabaseFile => Path.Combine(Root, "cache.db");
    public static string ApiKeysFile => Path.Combine(Root, "keys.bin");
    public static string LogFile => Path.Combine(Root, "logs", "phonexis.log");

    /// <summary>Plaintext key file used by Phonexis V1, imported on first run.</summary>
    /// <remarks>With PHONEXIS_DATA_DIR set it stays inside that folder: a separate data folder never imports real keys.</remarks>
    public static string LegacyApiKeysFile =>
        UsesCustomRoot
            ? Path.Combine(Root, "api_keys.env")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Phonexis", "api_keys.env");

    public static void EnsureDirectories()
    {
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(Path.Combine(Root, "logs"));
    }
}
