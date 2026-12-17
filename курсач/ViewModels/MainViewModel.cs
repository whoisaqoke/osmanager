using System.Collections.ObjectModel;
using OsBootManager.Infrastructure.Mvvm;
using OsBootManager.Services.Abstractions;
using OsBootManager.ViewModels.Pages;

namespace OsBootManager.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private readonly IAdminService _adminService;
    private readonly IGrubDetectionService _grubDetectionService;
    private readonly IThemeService _themeService;
    private readonly GrubViewModel _grubPage;
    private PageViewModelBase _selectedPage;
    private string? _grubSuggestionText;
    private bool _hasGrubSuggestion;

    public MainViewModel(
        ISystemInfoService systemInfoService,
        IAdminService adminService,
        IBcdService bcdService,
        IBackupService backupService,
        ILogService logService,
        IDialogService dialogService,
        IFileDialogService fileDialogService,
        IGrubDetectionService grubDetectionService,
        IWinPeInstallService winPeInstallService,
        IImageApplyService imageApplyService,
        IThemeService themeService)
    {
        _adminService = adminService ?? throw new ArgumentNullException(nameof(adminService));
        _grubDetectionService = grubDetectionService
            ?? throw new ArgumentNullException(nameof(grubDetectionService));
        _themeService = themeService ?? throw new ArgumentNullException(nameof(themeService));

        ArgumentNullException.ThrowIfNull(systemInfoService);
        ArgumentNullException.ThrowIfNull(bcdService);
        ArgumentNullException.ThrowIfNull(backupService);
        ArgumentNullException.ThrowIfNull(logService);
        ArgumentNullException.ThrowIfNull(dialogService);
        ArgumentNullException.ThrowIfNull(fileDialogService);
        ArgumentNullException.ThrowIfNull(winPeInstallService);
        ArgumentNullException.ThrowIfNull(imageApplyService);

        _grubPage = new GrubViewModel(grubDetectionService);

        Pages = new ObservableCollection<PageViewModelBase>
        {
            new OverviewViewModel(systemInfoService, bcdService),
            new BootEntriesViewModel(bcdService),
            _grubPage,
            new BootSettingsViewModel(bcdService, adminService, dialogService),
            new InstallViewModel(
                winPeInstallService,
                imageApplyService,
                bcdService,
                adminService,
                dialogService,
                fileDialogService),
            new BackupViewModel(bcdService, backupService, adminService, dialogService, fileDialogService),
            new LogViewModel(logService, dialogService, fileDialogService)
        };

        _selectedPage = Pages[0];

        OpenGrubPageCommand = new RelayCommand(OpenGrubPage);
        DismissGrubSuggestionCommand = new RelayCommand(DismissGrubSuggestion);
        ToggleThemeCommand = new RelayCommand(ToggleTheme);
    }

    public ObservableCollection<PageViewModelBase> Pages { get; }

    public PageViewModelBase SelectedPage
    {
        get => _selectedPage;
        set
        {
            if (value is null || !SetProperty(ref _selectedPage, value))
            {
                return;
            }

            _ = ActivateAsync(value);
        }
    }

    public bool IsElevated => _adminService.IsElevated;

    public string ElevationText => IsElevated
        ? "Администратор"
        : "Без прав администратора";

    public string AppVersion
    {
        get
        {
            var version = typeof(MainViewModel).Assembly.GetName().Version;
            return version is null ? "v0.5.0" : $"v{version.Major}.{version.Minor}.{version.Build}";
        }
    }

    public Task InitializeAsync() => ActivateAsync(SelectedPage);

    /// <summary>Баннер о найденном GRUB: приложение только показывает его, не изменяя BCD.</summary>
    public bool HasGrubSuggestion
    {
        get => _hasGrubSuggestion;
        private set => SetProperty(ref _hasGrubSuggestion, value);
    }

    public string? GrubSuggestionText
    {
        get => _grubSuggestionText;
        private set => SetProperty(ref _grubSuggestionText, value);
    }

    public RelayCommand OpenGrubPageCommand { get; }

    public RelayCommand DismissGrubSuggestionCommand { get; }

    public RelayCommand ToggleThemeCommand { get; }

    /// <summary>Глиф кнопки смены темы: солнце в тёмной теме, месяц в светлой.</summary>
    public string ThemeIcon => _themeService.IsLight ? "\uE708" : "\uE706";

    public string ThemeToggleToolTip => _themeService.IsLight
        ? "Переключить на тёмную тему"
        : "Переключить на светлую тему";

    private void ToggleTheme()
    {
        _themeService.Toggle();
        OnPropertyChanged(nameof(ThemeIcon));
        OnPropertyChanged(nameof(ThemeToggleToolTip));
    }

    /// <summary>
    /// После загрузки первого раздела ищет GRUB в фоне и предлагает открыть раздел.
    /// Ничего не изменяет: только показывает найденные системы.
    /// </summary>
    public async Task DetectGrubAsync()
    {
        try
        {
            var scan = await _grubDetectionService.ScanAsync();
            var candidates = scan.Loaders.Where(loader => !loader.IsStale).ToList();

            if (candidates.Count == 0)
            {
                return;
            }

            GrubSuggestionText = candidates.Count == 1
                ? $"Обнаружен загрузчик GRUB «{candidates[0].Description}». Открыть раздел «Другие системы»?"
                : $"Обнаружены загрузчики GRUB ({candidates.Count}). Открыть раздел «Другие системы»?";

            HasGrubSuggestion = true;
        }
        catch (Exception)
        {
            // Фоновая проверка не должна мешать запуску приложения.
        }
    }

    private void OpenGrubPage()
    {
        SelectedPage = _grubPage;
        HasGrubSuggestion = false;
    }

    private void DismissGrubSuggestion() => HasGrubSuggestion = false;

    private async Task ActivateAsync(PageViewModelBase page)
    {
        try
        {
            await page.LoadAsync();
        }
        catch (Exception ex)
        {
            page.SetError($"Не удалось загрузить раздел: {ex.Message}");
        }
    }
}
