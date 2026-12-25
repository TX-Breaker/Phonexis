using System.IO;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using Phonexis.Services;
using Phonexis.ViewModels;

namespace Phonexis;

public partial class App : Application
{
    public static IServiceProvider Services { get; private set; } = null!;

    private SingleInstance? _instance;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            Start(e);
        }
        catch (Exception ex)
        {
            // Without this the error box would leave a process with no window, blocking every later start.
            new LogService().Error("Startup failed", ex);
            MessageBox.Show(I18n.Instance.Format("StartupFailedFormat", ex.Message, AppPaths.LogFile), "Phonexis",
                            MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private void Start(StartupEventArgs e)
    {
        // A second launch hands its list to the window already open and leaves.
        var file = e.Args.FirstOrDefault(File.Exists) is { } arg ? Path.GetFullPath(arg) : null;
        _instance = new SingleInstance(AppPaths.Root);
        if (!_instance.IsFirst && _instance.SendToFirst(file))
        {
            Shutdown();
            return;
        }

        // 3.0.1 moved the data from ...\Phonexis\V2 to ...\V3: copy it over once (a custom folder is left alone).
        var migrated = AppPaths.UsesCustomRoot
            ? Array.Empty<string>()
            : AppPaths.MigrateFromV2(AppPaths.LegacyV2Root, AppPaths.Root);
        AppPaths.EnsureDirectories();

        var services = new ServiceCollection();
        services.AddSingleton<ILogService, LogService>();
        services.AddSingleton<ISettingsService, SettingsService>();
        services.AddSingleton<IApiKeyStore, ApiKeyStore>();
        services.AddSingleton<ICacheService, CacheService>();
        services.AddSingleton<IYouTubeService, YouTubeService>();
        services.AddSingleton<ISessionService, SessionService>();
        services.AddSingleton<IThemeService, ThemeService>();
        services.AddSingleton<IUserDialogs, UserDialogs>();
        services.AddSingleton<IPlaylistImportService, PlaylistImportService>();
        services.AddSingleton<Services.Downloads.DownloaderRegistry>();
        services.AddSingleton<MainViewModel>();
        Services = services.BuildServiceProvider();

        var log = Services.GetRequiredService<ILogService>();
        log.Info($"Phonexis {AppInfo.Version} starting");
        if (migrated.Count > 0) log.Info($"Data copied from {AppPaths.LegacyV2Root}: {string.Join(", ", migrated)}");

        DispatcherUnhandledException += OnUnhandledException;

        Services.GetRequiredService<ICacheService>().Initialize();

        var settings = Services.GetRequiredService<ISettingsService>().Settings;
        I18n.Instance.SetLanguage(settings.Language);
        Services.GetRequiredService<IThemeService>().Apply(settings.Theme);

        var window = new MainWindow(Services.GetRequiredService<MainViewModel>(),
                                    Services.GetRequiredService<ISettingsService>());
        MainWindow = window;
        window.Show();

        // "Open with Phonexis" / double-click on a .phonexis or .txt list.
        var viewModel = Services.GetRequiredService<MainViewModel>();
        if (file != null)
            window.Dispatcher.BeginInvoke(() => viewModel.LoadFileFromPath(file));

        // Tell people on an old version that a new one exists (GitHub Releases, once per start, in the background).
        window.Dispatcher.BeginInvoke(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(4));
            await viewModel.CheckForUpdatesAsync(manual: false);
        }, DispatcherPriority.ApplicationIdle);

        if (_instance.IsFirst)
            _instance.Listen(message => window.Dispatcher.BeginInvoke(() =>
            {
                BringToFront(window);
                if (message != SingleInstance.ActivateMessage && File.Exists(message))
                {
                    log.Info($"List handed over by a second launch: {message}");
                    viewModel.LoadFileFromPath(message);
                }
            }));
    }

    private static void BringToFront(Window window)
    {
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        window.Activate();
        window.Topmost = true;   // Activate alone may only flash the taskbar button
        window.Topmost = false;
        window.Focus();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _instance?.Dispose();
        base.OnExit(e);
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Services.GetService<ILogService>()?.Error("Unhandled exception", e.Exception);
        MessageBox.Show(e.Exception.Message, "Phonexis", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}

public static class AppInfo
{
    public const string Version = "3.0.2";
    public const string GitHubOwner = "TX-Breaker";
    public const string GitHubRepo = "Phonexis";
    public const string GitHubUrl = "https://github.com/" + GitHubOwner + "/" + GitHubRepo;
    public const string ApiKeyHelpUrl = "https://developers.google.com/youtube/v3/getting-started";
}
