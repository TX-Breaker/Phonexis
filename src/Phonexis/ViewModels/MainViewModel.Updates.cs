using System.IO;
using System.Net.Http;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Phonexis.Core.Updates;
using Phonexis.Services;

namespace Phonexis.ViewModels;

/// <summary>
/// Tells people on an old version that a new one exists. The check itself lives in Phonexis.Core
/// (platform-neutral); this part only shows the banner and opens the right download.
/// </summary>
public partial class MainViewModel
{
    private static readonly HttpClient UpdateHttp = new() { Timeout = TimeSpan.FromSeconds(15) };
    private UpdateInfo? _update;

    [ObservableProperty] private bool _showUpdateBanner;
    [ObservableProperty] private string _updateBannerText = string.Empty;
    [ObservableProperty] private string _updateDownloadText = string.Empty;

    /// <summary>The installer leaves an uninstaller next to the exe; a portable copy has none.</summary>
    private static bool IsInstalledCopy => File.Exists(Path.Combine(AppContext.BaseDirectory, "unins000.exe"));

    public enum UpdateCheckResult { UpToDate, Available, Failed }

    /// <summary>Startup (automatic, respects the setting and skipped versions) or About (manual).</summary>
    public async Task<UpdateCheckResult> CheckForUpdatesAsync(bool manual)
    {
        if (!manual && !_settings.Settings.CheckForUpdates) return UpdateCheckResult.UpToDate;
        try
        {
            var checker = new UpdateChecker(UpdateHttp, AppInfo.GitHubOwner, AppInfo.GitHubRepo);
            var current = Version.Parse(AppInfo.Version);
#if DEBUG
            // Debug builds only: pretend to be an older version to see the banner against the real GitHub release.
            if (Version.TryParse(Environment.GetEnvironmentVariable("PHONEXIS_PRETEND_VERSION"), out var pretend)) current = pretend;
#endif
            var update = await checker.CheckAsync(current, PlatformInfo.Current(IsInstalledCopy));
            _settings.Settings.LastUpdateCheckUtc = DateTimeOffset.UtcNow;
            _settings.Save();

            if (update == null) return UpdateCheckResult.UpToDate;
            var version = update.Release.Version.ToString(3);
            _log.Info($"Update available: {version} ({update.DownloadUrl})");
            if (!manual && _settings.Settings.SkippedUpdateVersion == version) return UpdateCheckResult.Available;

            _update = update;
            UpdateBannerText = L.Format("UpdateAvailableFormat", version, current.ToString(3));
            UpdateDownloadText = L.Format("UpdateDownloadFormat", version);
            ShowUpdateBanner = true;
            return UpdateCheckResult.Available;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            _log.Warn($"Update check failed: {ex.Message}");
            return UpdateCheckResult.Failed;
        }
    }

    [RelayCommand]
    private void DownloadUpdate()
    {
        if (_update == null) return;
        OpenInBrowser(_update.DownloadUrl);
        ShowUpdateBanner = false;
    }

    [RelayCommand]
    private void OpenReleaseNotes()
    {
        if (_update != null) OpenInBrowser(_update.Release.PageUrl);
    }

    [RelayCommand]
    private void SkipUpdate()
    {
        if (_update == null) return;
        _settings.Settings.SkippedUpdateVersion = _update.Release.Version.ToString(3);
        _settings.Save();
        ShowUpdateBanner = false;
    }

    [RelayCommand]
    private void DismissUpdate() => ShowUpdateBanner = false;

    private void OpenInBrowser(string url)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = url, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _log.Warn($"Could not open {url}: {ex.Message}");
        }
    }
}
