using System.IO;

namespace Phonexis.Services;

/// <summary>Writes that cannot leave half a file behind, and a way to put a damaged file aside without losing it.</summary>
public static class SafeFile
{
    public static void WriteAllText(string path, string text) => Replace(path, tmp => File.WriteAllText(tmp, text));
    public static void WriteAllBytes(string path, byte[] bytes) => Replace(path, tmp => File.WriteAllBytes(tmp, bytes));

    private static void Replace(string path, Action<string> write)
    {
        var tmp = path + ".tmp";
        write(tmp);
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>Renames a damaged file to "name.damaged-date"; returns the new path, or null when it could not be moved.</summary>
    public static string? SetAside(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var aside = $"{path}.damaged-{DateTime.Now:yyyyMMdd-HHmmssfff}";
            File.Move(path, aside);
            return aside;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
