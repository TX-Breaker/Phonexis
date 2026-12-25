using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Phonexis.Models;

namespace Phonexis.Services;

public interface ISessionService
{
    bool SessionExists { get; }
    SessionState? Load();
    bool Save(SessionState state);

    /// <summary>Copies the saved session into the backups folder as a .phonexis list; returns its path, or null.</summary>
    string? Backup();

    /// <summary>Where a session that could not be read was put aside; null when the last load went well.</summary>
    string? DamagedCopy { get; }
    void Delete();
}

public class SessionService : ISessionService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly ILogService _log;

    public SessionService(ILogService log)
    {
        _log = log;
    }

    private const int BackupsKept = 20;

    public static string BackupFolder => Path.Combine(AppPaths.Root, "backups");

    public string? DamagedCopy { get; private set; }

    public bool SessionExists => File.Exists(AppPaths.SessionFile);

    public SessionState? Load()
    {
        try
        {
            if (!SessionExists) return null;
            var state = JsonSerializer.Deserialize<SessionState>(File.ReadAllText(AppPaths.SessionFile), JsonOptions);
            return SessionSanitizer.Clean(state) ? state : null;
        }
        catch (JsonException ex)
        {
            // Put it aside: the next autosave would otherwise overwrite what is left of the user's work.
            DamagedCopy = SafeFile.SetAside(AppPaths.SessionFile);
            _log.Error($"Session unreadable, put aside as {DamagedCopy}", ex);
            return null;
        }
        catch (Exception ex)
        {
            _log.Error("Failed to load session", ex);
            return null;
        }
    }

    public bool Save(SessionState state)
    {
        try
        {
            state.SavedAt = DateTime.Now;
            SafeFile.WriteAllText(AppPaths.SessionFile, JsonSerializer.Serialize(state, JsonOptions));
            return true;
        }
        catch (Exception ex)
        {
            _log.Error("Failed to save session", ex);
            return false;
        }
    }

    public string? Backup()
    {
        try
        {
            if (Load() is not { } state) return null;
            Directory.CreateDirectory(BackupFolder);
            var path = Path.Combine(BackupFolder, $"session-{DateTime.Now:yyyyMMdd-HHmmssfff}{ListFileService.Extension}");
            ListFileService.Save(path, state);
            foreach (var old in Directory.GetFiles(BackupFolder, "session-*" + ListFileService.Extension)
                                         .OrderByDescending(f => f, StringComparer.Ordinal).Skip(BackupsKept))
                File.Delete(old);
            return path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Error("Session backup failed", ex);
            return null;
        }
    }

    public void Delete()
    {
        try
        {
            if (SessionExists) File.Delete(AppPaths.SessionFile);
        }
        catch (Exception ex)
        {
            _log.Error("Failed to delete session", ex);
        }
    }
}
