using System.Diagnostics;
using System.Windows;
using Phonexis.Services;

namespace Phonexis.Views;

public partial class AboutDialog : Window
{
    private readonly Func<Task<ViewModels.MainViewModel.UpdateCheckResult>>? _checkForUpdates;

    public AboutDialog(Func<Task<ViewModels.MainViewModel.UpdateCheckResult>>? checkForUpdates = null)
    {
        InitializeComponent();
        _checkForUpdates = checkForUpdates;
        CheckUpdatesButton.Visibility = checkForUpdates == null ? Visibility.Collapsed : Visibility.Visible;
        VersionText.Text = I18n.Instance.Format("AboutVersionFormat", AppInfo.Version);
    }

    private void GitHub_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = AppInfo.GitHubUrl, UseShellExecute = true });
        }
        catch
        {
            // Browser launch failure is non-fatal.
        }
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        if (_checkForUpdates == null) return;
        CheckUpdatesButton.IsEnabled = false;
        UpdateStatus.Visibility = Visibility.Visible;
        UpdateStatus.Text = I18n.Instance["UpdateChecking"];
        var result = await _checkForUpdates();
        UpdateStatus.Text = result switch
        {
            ViewModels.MainViewModel.UpdateCheckResult.Available => I18n.Instance["UpdateFoundSeeBanner"],
            ViewModels.MainViewModel.UpdateCheckResult.Failed => I18n.Instance["UpdateCheckFailed"],
            _ => I18n.Instance.Format("UpdateUpToDateFormat", AppInfo.Version)
        };
        CheckUpdatesButton.IsEnabled = true;
    }
}
