using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Phonexis.Models;

namespace Phonexis.Services;

public interface ISettingsService
{
    AppSettings Settings { get; }
    void Save();
}

public class SettingsService : ISettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly ILogService _log;

    public AppSettings Settings { get; }

    public SettingsService(ILogService log)
    {
        _log = log;
        Settings = Load();
    }

    private AppSettings Load()
    {
        try
        {
            if (File.Exists(AppPaths.SettingsFile))
            {
                var json = File.ReadAllText(AppPaths.SettingsFile);
                try
                {
                    if (JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) is { } loaded) return Complete(loaded);
                }
                catch (JsonException ex)
                {
                    // Typically one value from a newer version: keep a copy and save everything else.
                    File.Copy(AppPaths.SettingsFile, AppPaths.SettingsFile + ".damaged", overwrite: true);
                    _log.Error("Some settings unreadable, keeping the others", ex);
                    return Recover(json);
                }
            }
        }
        catch (Exception ex)
        {
            _log.Error("Failed to load settings, using defaults", ex);
        }
        return new AppSettings();
    }

    /// <summary>Reads the file one value at a time and leaves the unreadable ones at their default.</summary>
    public static AppSettings Recover(string json)
    {
        JsonObject? stored;
        try { stored = JsonNode.Parse(json) as JsonObject; }
        catch (JsonException) { stored = null; }
        return stored == null ? new AppSettings() : Complete((AppSettings)Fill(new AppSettings(), stored));
    }

    private static object Fill(object target, JsonObject stored)
    {
        foreach (var property in target.GetType().GetProperties().Where(p => p.CanWrite))
        {
            if (!stored.TryGetPropertyValue(property.Name, out var node) || node == null) continue;
            if (node is JsonObject child && property.GetValue(target) is { } nested)
            {
                Fill(nested, child);
                continue;
            }
            try { property.SetValue(target, node.Deserialize(property.PropertyType, JsonOptions)); }
            catch (JsonException) { /* this value stays at its default */ }
        }
        return target;
    }

    private static AppSettings Complete(AppSettings settings)
    {
        settings.Download ??= new DownloadOptions();
        settings.Language ??= "en";
        return settings;
    }

    public void Save()
    {
        try
        {
            SafeFile.WriteAllText(AppPaths.SettingsFile, JsonSerializer.Serialize(Settings, JsonOptions));
        }
        catch (Exception ex)
        {
            _log.Error("Failed to save settings", ex);
        }
    }
}
