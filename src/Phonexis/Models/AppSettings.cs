namespace Phonexis.Models;

public enum AppTheme { System, Light, Dark }

/// <summary>User preferences persisted to settings.json.</summary>
public class AppSettings
{
    public string Language { get; set; } = "en";
    public AppTheme Theme { get; set; } = AppTheme.System;
    public bool TestMode { get; set; }
    public bool CacheOnlyMode { get; set; }
    public int MaxResults { get; set; } = 5;

    /// <summary>Free search first saves API quota; the API steps in only when free search fails.</summary>
    public SearchEngineMode SearchMode { get; set; } = SearchEngineMode.FreeThenApi;

    // Window placement (null = let Windows decide). Nullable instead of NaN:
    // System.Text.Json cannot serialize NaN and would break settings persistence.
    public double WindowWidth { get; set; } = 1240;
    public double WindowHeight { get; set; } = 800;
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public bool WindowMaximized { get; set; }

    public bool FirstRunCompleted { get; set; }

    /// <summary>The user chose to keep the readable key file of Phonexis V1.</summary>
    public bool KeepLegacyKeysFile { get; set; }

    /// <summary>Highlight the most likely result for each song (Enter picks it).</summary>
    public bool AutoPreselect { get; set; } = true;

    /// <summary>Strip file-name noise (track numbers, bitrates, promo tags) from search queries.</summary>
    public bool CleanFileNames { get; set; } = true;

    /// <summary>Also drop mix/version tags — off by default, they can change the right pick.</summary>
    public bool CleanFileNamesRemoveMixTags { get; set; }

    public DownloadOptions Download { get; set; } = new();

    /// <summary>Ask GitHub Releases for a newer version at startup (nothing else is sent).</summary>
    public bool CheckForUpdates { get; set; } = true;
    public DateTimeOffset? LastUpdateCheckUtc { get; set; }

    /// <summary>"Skip this version": no banner for this one, the next release shows again.</summary>
    public string? SkippedUpdateVersion { get; set; }
}
