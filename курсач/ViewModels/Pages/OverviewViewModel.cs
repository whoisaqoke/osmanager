using OsBootManager.Infrastructure.Mvvm;
using OsBootManager.Models.Bcd;
using OsBootManager.Models.System;
using OsBootManager.Services.Abstractions;

namespace OsBootManager.ViewModels.Pages;

public sealed class OverviewViewModel : PageViewModelBase
{
    private readonly ISystemInfoService _systemInfoService;
    private readonly IBcdService _bcdService;
    private SystemOverview? _overview;
    private string _lastUpdatedText = "—";
    private string? _bcdError;

    public OverviewViewModel(ISystemInfoService systemInfoService, IBcdService bcdService)
    {
        _systemInfoService = systemInfoService
            ?? throw new ArgumentNullException(nameof(systemInfoService));
        _bcdService = bcdService ?? throw new ArgumentNullException(nameof(bcdService));

        RefreshCommand = new AsyncRelayCommand(RefreshAsync);
    }

    public override string Title => "Обзор";

    public override string Description => "Состояние Windows и хранилища конфигурации загрузки.";

    public override string Icon => "\uE80F";

    public AsyncRelayCommand RefreshCommand { get; }

    public SystemOverview? Overview
    {
        get => _overview;
        private set
        {
            if (!SetProperty(ref _overview, value))
            {
                return;
            }

            OnPropertyChanged(nameof(IsElevated));
            OnPropertyChanged(nameof(OperatingSystem));
            OnPropertyChanged(nameof(DisplayVersion));
            OnPropertyChanged(nameof(Build));
            OnPropertyChanged(nameof(Architecture));
            OnPropertyChanged(nameof(FirmwareText));
            OnPropertyChanged(nameof(PrivilegesText));
            OnPropertyChanged(nameof(PrivilegesDetails));
            OnPropertyChanged(nameof(ElevationModeText));
            OnPropertyChanged(nameof(EntryCountText));
            OnPropertyChanged(nameof(DefaultEntryText));
            OnPropertyChanged(nameof(TimeoutText));
            OnPropertyChanged(nameof(BootManagerPath));
            OnPropertyChanged(nameof(IsBcdDataAvailable));
            OnPropertyChanged(nameof(BcdStatusText));
        }
    }

    public bool IsElevated => Overview?.IsElevated ?? false;

    public string OperatingSystem => Overview?.OperatingSystem ?? "Загрузка…";

    public string DisplayVersion => Overview?.DisplayVersion ?? "—";

    public string Build => Overview?.Build ?? "—";

    public string Architecture => Overview?.Architecture ?? "—";

    public string FirmwareText => Overview?.Firmware switch
    {
        FirmwareKind.Uefi => "UEFI",
        FirmwareKind.Bios => "BIOS",
        _ => "Неизвестно"
    };

    public string PrivilegesText => IsElevated ? "Администратор" : "Обычный пользователь";

    public string PrivilegesDetails => IsElevated
        ? "Повышенные права получены. Изменение BCD разрешено."
        : "Нет повышенных прав. bcdedit не сможет открыть хранилище BCD.";

    public string ElevationModeText => IsElevated ? "Повышенный" : "Ограниченный";

    public bool IsBcdDataAvailable => Overview?.BcdEntryCount.HasValue == true;

    public string EntryCountText => Overview?.BcdEntryCount?.ToString() ?? "—";

    public string DefaultEntryText => Overview?.DefaultEntryDescription ?? "—";

    public string TimeoutText => Overview?.TimeoutSeconds is { } timeout
        ? $"{timeout} с"
        : "—";

    public string BootManagerPath => Overview?.BootManagerPath ?? "—";

    public string BcdStatusText
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(_bcdError))
            {
                return _bcdError;
            }

            if (IsBcdDataAvailable)
            {
                return "Данные BCD загружены.";
            }

            return IsElevated
                ? "Данные BCD не загружены."
                : "Нет прав администратора: чтение BCD недоступно.";
        }
    }

    public string LastUpdatedText
    {
        get => _lastUpdatedText;
        private set => SetProperty(ref _lastUpdatedText, value);
    }

    public async Task RefreshAsync()
    {
        IsBusy = true;
        ClearError();

        try
        {
            var overview = await _systemInfoService.GetOverviewAsync();

            BcdStore? store = null;
            string? bcdError = null;

            if (overview.IsElevated)
            {
                try
                {
                    store = await _bcdService.GetStoreAsync();
                }
                catch (BcdOperationException ex)
                {
                    bcdError = ex.Message;
                }
            }

            _bcdError = bcdError;

            Overview = store is null
                ? overview
                : overview with
                {
                    BcdEntryCount = store.BootLoaderCount,
                    DefaultEntryDescription = store.DefaultEntry?.Description,
                    TimeoutSeconds = store.TimeoutSeconds,
                    BootManagerPath = store.BootManagerPath ?? store.BootManagerDevice
                };

            // Статус зависит и от данных, и от ошибки чтения, поэтому обновляем его явно.
            OnPropertyChanged(nameof(BcdStatusText));
            LastUpdatedText = DateTime.Now.ToString("HH:mm:ss");
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Не удалось получить сведения о системе: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public override Task LoadAsync(CancellationToken cancellationToken = default)
        => RefreshAsync();
}
