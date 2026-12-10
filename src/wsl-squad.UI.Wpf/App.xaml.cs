using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;

using WslSquad.Core.Dtos;
using WslSquad.Core.Repositories;
using WslSquad.Core.Services;
using WslSquad.Presentation.Gui.ViewModels;
using WslSquad.Presentation.Localization;
using WslSquad.UI.Wpf.Services;
using WslSquad.UI.Wpf.Views;

namespace WslSquad.UI.Wpf;

public partial class App : Application
{
    private ILoggerService? _logger;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnDispatcherUnhandledException;

        if (!WslService.IsAvailable())
        {
            MessageBox.Show(
                Localizer.Instance["StartupWslMissing"],
                Localizer.Instance["AppName"],
                MessageBoxButton.OK,
                MessageBoxImage.Error);

            Shutdown(1);

            return;
        }

        string assets = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "wsl-squad");
        Directory.CreateDirectory(assets);

        CatalogBootstrap.Ensure(assets);
        Localizer.Instance.LoadLanguages(Path.Combine(assets, "languages"));
        Localizer.Instance.UsePreferences(new ConfigRepository(assets));
        FontFaceResolver.LoadCatalog(assets);

        WpfThemeService theme = new(assets);
        WpfLanguageService languages = new(assets);
        theme.ApplyPalette();
        theme.ApplyFace();

        ServiceFactory factory = new();
        IFleetService fleet = factory.CreateFleetService(assets);
        ILoggerService logger = factory.CreateLoggerService();
        _logger = logger;
        VelopackAppUpdateService updates = new();

        MainWindowViewModel viewModel = new(
            factory.CreateInstanceService(assets),
            fleet,
            theme,
            languages,
            factory.CreatePackCatalogService(assets),
            new WpfDialogs(),
            logger,
            updates);

        MainWindow window = new() { DataContext = viewModel };
        MainWindow = window;

        viewModel.RefreshCommand.Execute(null);
        window.Show();
        _ = viewModel.CheckForUpdatesInBackgroundAsync();
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        try
        {
            _logger?.Write(new LogEntryDto
            {
                When = DateTime.UtcNow,
                Level = "ERROR",
                Message = e.Exception.ToString(),
            });
        }
        catch (Exception logException) when (logException is IOException or UnauthorizedAccessException)
        {
            Trace.TraceError($"[App] Failed to log unhandled exception: {logException}");
        }

        MessageBox.Show(
            Localizer.Instance.Format("StartupUnexpectedError", e.Exception.Message),
            Localizer.Instance["AppName"],
            MessageBoxButton.OK,
            MessageBoxImage.Error);

        e.Handled = true;

        if (MainWindow is null || !MainWindow.IsVisible)
        {
            Shutdown(1);
        }
    }
}
