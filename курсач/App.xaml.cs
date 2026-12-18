using System.Windows;
using OsBootManager.Infrastructure.Execution;
using OsBootManager.Infrastructure.Storage;
using OsBootManager.Infrastructure.Windows;
using OsBootManager.Services.Bcd;
using OsBootManager.Services.Grub;
using OsBootManager.Services.Install;
using OsBootManager.Services.Platform;
using OsBootManager.Services.UI;
using OsBootManager.ViewModels;
using OsBootManager.Views;

namespace OsBootManager;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Composition root: зависимости собираются вручную, без DI-контейнера.
        var adminService = new AdminService();
        var systemInfoService = new SystemInfoService(adminService);
        var logService = new LogService();
        var processRunner = new ProcessRunner();
        var bcdService = new BcdService(processRunner, adminService, logService);
        var backupService = new BackupService(bcdService.BackupDirectory, logService);
        var dialogService = new DialogService();
        var fileDialogService = new FileDialogService();
        var grubDetectionService = new GrubDetectionService(
            bcdService,
            adminService,
            systemInfoService,
            new EfiFileScanner(),
            logService);
        var isoMounter = new IsoMounter();
        var themeService = new ThemeService();
        var winPeInstallService = new WinPeInstallService(
            bcdService,
            isoMounter,
            systemInfoService,
            adminService,
            processRunner,
            logService);
        var imageApplyService = new ImageApplyService(
            isoMounter,
            bcdService,
            adminService,
            processRunner,
            logService);
        var mainViewModel = new MainViewModel(
            systemInfoService,
            adminService,
            bcdService,
            backupService,
            logService,
            dialogService,
            fileDialogService,
            grubDetectionService,
            winPeInstallService,
            imageApplyService,
            themeService);

        var window = new MainWindow
        {
            DataContext = mainViewModel
        };

        MainWindow = window;
        window.Loaded += async (_, _) =>
        {
            await mainViewModel.InitializeAsync();
            await mainViewModel.DetectGrubAsync();
        };
        window.Show();
    }
}
