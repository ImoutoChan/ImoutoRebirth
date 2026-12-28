using System.IO;
using System.Windows;
using System.Windows.Threading;
using ImoutoRebirth.Navigator.Services;
using ImoutoRebirth.Navigator.Slices.FileInfo;
using ImoutoRebirth.Navigator.Slices.TagSources;
using ImoutoRebirth.Navigator.ViewModel;
using Serilog;

namespace ImoutoRebirth.Navigator;

public partial class App : Application
{
    private VlcLibraryImages? _videoLibraries;

    public App() => Startup += async (_, _) =>
    {
        try
        {
            await RunApp();
        }
        catch (Exception e)
        {
            Log.Error(e, "Error during application startup");
            Application.Current.Shutdown();
        }
    };

    private async Task RunApp()
    {
        var videoLibraries = VlcLibraryImages.PrepareAsync(
            Path.Combine(AppContext.BaseDirectory, "libvlc", IntPtr.Size == 4 ? "win-x86" : "win-x64"));

        var splashScreen = new SplashScreen(@"\Resources\Icon\splashscreen.png");
        splashScreen.Show(autoClose: false, topMost: false);
        
        var settingsUpgradeService = ServiceLocator.GetService<ISettingsUpgradeService>();
        settingsUpgradeService.UpgradeSettingsIfRequired();
        ImoutoRebirth.Backup.Core.Configuration.Profiles.Initialize("Navigator", Settings.Default);

        MainWindowVM = new MainWindowVM();
        await MainWindowVM.InitializeContextAsync();
        _videoLibraries = await videoLibraries;

        var refresh = MainWindowVM.RefreshCommand.ExecuteAsync(null);
        MainWindowVM.ShowWindow();
        splashScreen.Close(fadeoutDuration: TimeSpan.FromMilliseconds(100));

        await refresh;

        _ = Task.Run(async () =>
        {
            await MainWindowVM.Settings.Updates.CheckForUpdatesOnStartupAsync();
        });
    }

    public static Guid AppGuid = Guid.NewGuid();

    internal static MainWindowVM? MainWindowVM { get; private set; }

    protected override async void OnStartup(StartupEventArgs startupEventArgs)
    {
        if (startupEventArgs.Args is [SourceConfigurationStore.Command, ..])
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Shutdown(await SourceConfigurationStore.RunCommandAsync(startupEventArgs.Args));
            return;
        }

        var logDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ImoutoRebirth.Navigator", "logs");

        Directory.CreateDirectory(logDirectory);

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Debug()
            .WriteTo.Console()
            .WriteTo.File(Path.Combine(logDirectory, "log.txt"), rollingInterval: RollingInterval.Day, retainedFileCountLimit: 10)
            .Enrich.WithThreadId()
            .Enrich.WithThreadName()
            .CreateLogger();

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Error(e.Exception, "Dispatcher Unhandled exception");
            e.SetObserved();
        };
        
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            Log.Error((Exception)e.ExceptionObject, "Dispatcher Unhandled exception: " + e.IsTerminating);
        };

        ThemeService.Initialize(this);

        base.OnStartup(startupEventArgs);
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error(e.Exception, "Dispatcher Unhandled exception");
        e.Handled = true;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _videoLibraries?.Dispose();
        Log.Information("Application Exiting");
        Log.CloseAndFlush();

        base.OnExit(e);
    }
}
