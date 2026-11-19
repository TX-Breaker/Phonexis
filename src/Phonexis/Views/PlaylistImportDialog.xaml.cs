using System.Net.Http;
using System.Windows;
using Phonexis.Models;
using Phonexis.Services;

namespace Phonexis.Views;

public partial class PlaylistImportDialog : Window
{
    private readonly IPlaylistImportService _importer;
    private bool _importing;

    public PlaylistImport? Result { get; private set; }
    public bool PreselectVideos => PreselectCheck.IsChecked == true;

    public PlaylistImportDialog(IPlaylistImportService importer, string? initialUrl)
    {
        InitializeComponent();
        _importer = importer;
        UrlBox.Text = initialUrl ?? "";
        UrlBox.SelectAll();
        UrlBox.Focus();
    }

    private async void Import_Click(object sender, RoutedEventArgs e)
    {
        if (_importing) return;
        var url = UrlBox.Text.Trim();
        if (url.Length == 0) return;

        _importing = true;
        ImportButton.IsEnabled = false;
        Cursor = System.Windows.Input.Cursors.Wait;
        StatusText.Text = I18n.Instance["PlaylistImporting"];
        StatusText.Visibility = Visibility.Visible;

        try
        {
            Result = await _importer.LoadAsync(url);
            DialogResult = true;
        }
        catch (Exception ex) when (ex is PlaylistNotFoundException or TimeoutException or HttpRequestException)
        {
            StatusText.Text = ex is PlaylistNotFoundException
                ? I18n.Instance["PlaylistNotFound"]
                : I18n.Instance.Format("PlaylistImportFailedFormat", ex.Message);
        }
        finally
        {
            _importing = false;
            ImportButton.IsEnabled = true;
            Cursor = System.Windows.Input.Cursors.Arrow;
        }
    }
}
