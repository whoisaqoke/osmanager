using System.Collections.ObjectModel;
using System.Globalization;
using OsBootManager.Infrastructure.Mvvm;
using OsBootManager.Models.Bcd;
using OsBootManager.Services.Abstractions;
using OsBootManager.ViewModels.Options;

namespace OsBootManager.ViewModels.Pages;

/// <summary>
/// Раздел «Настройки загрузки»: тайм-аут, запись по умолчанию,
/// отображение меню и политика меню загрузки.
/// Каждое изменение подтверждается и предваряется обязательным экспортом BCD.
/// </summary>
public sealed class BootSettingsViewModel : PageViewModelBase
{
    private const int MinTimeoutSeconds = 0;
    private const int MaxTimeoutSeconds = 999;

    private readonly IBcdService _bcdService;
    private readonly IAdminService _adminService;
    private readonly IDialogService _dialogService;

    private BcdStore? _store;
    private bool? _currentDisplayBootMenu;
    private BootMenuPolicy? _currentPolicy;

    private string _timeoutInput = string.Empty;
    private string _currentTimeoutText = "не задан";
    private string _currentDefaultText = "не определена";
    private string _currentMenuVisibilityText = "не задано";
    private string _currentPolicyText = "не задано";
    private string _policyTargetText = "не определена";
    private string _lastUpdatedText = "—";

    private BootEntryOption? _selectedDefaultEntry;
    private BootMenuVisibilityOption? _selectedMenuVisibility;
    private BootMenuPolicyOption? _selectedPolicy;

    private string? _statusMessage;
    private bool _statusIsError;

    public BootSettingsViewModel(
        IBcdService bcdService,
        IAdminService adminService,
        IDialogService dialogService)
    {
        _bcdService = bcdService ?? throw new ArgumentNullException(nameof(bcdService));
        _adminService = adminService ?? throw new ArgumentNullException(nameof(adminService));
        _dialogService = dialogService ?? throw new ArgumentNullException(nameof(dialogService));

        MenuVisibilityOptions = new[]
        {
            new BootMenuVisibilityOption(true, "Показывать меню", "displaybootmenu = yes"),
            new BootMenuVisibilityOption(false, "Не показывать меню", "displaybootmenu = no")
        };

        PolicyOptions = new[]
        {
            new BootMenuPolicyOption(
                BootMenuPolicy.Standard,
                "Standard",
                "Стандартное меню Windows"),
            new BootMenuPolicyOption(
                BootMenuPolicy.Legacy,
                "Legacy",
                "Классическое меню загрузки")
        };

        RefreshCommand = new AsyncRelayCommand(RefreshAsync, () => !IsBusy);
        ApplyTimeoutCommand = new AsyncRelayCommand(ApplyTimeoutAsync, () => CanApplyTimeout);
        ApplyDefaultCommand = new AsyncRelayCommand(ApplyDefaultAsync, () => CanApplyDefault);
        ApplyMenuVisibilityCommand = new AsyncRelayCommand(
            ApplyMenuVisibilityAsync,
            () => CanApplyMenuVisibility);
        ApplyPolicyCommand = new AsyncRelayCommand(ApplyPolicyAsync, () => CanApplyPolicy);
    }

    public override string Title => "Настройки загрузки";

    public override string Description =>
        "Тайм-аут меню, запись по умолчанию и отображение меню загрузки в реальном BCD.";

    public override string Icon => "\uE713";

    public ObservableCollection<BootEntryOption> DefaultEntryOptions { get; } = new();

    public IReadOnlyList<BootMenuVisibilityOption> MenuVisibilityOptions { get; }

    public IReadOnlyList<BootMenuPolicyOption> PolicyOptions { get; }

    public AsyncRelayCommand RefreshCommand { get; }

    public AsyncRelayCommand ApplyTimeoutCommand { get; }

    public AsyncRelayCommand ApplyDefaultCommand { get; }

    public AsyncRelayCommand ApplyMenuVisibilityCommand { get; }

    public AsyncRelayCommand ApplyPolicyCommand { get; }

    public bool CanMutate => _adminService.IsElevated;

    public string BackupDirectoryText => _bcdService.BackupDirectory;

    public string TimeoutInput
    {
        get => _timeoutInput;
        set
        {
            if (!SetProperty(ref _timeoutInput, value))
            {
                return;
            }

            OnPropertyChanged(nameof(TimeoutValidationMessage));
            OnPropertyChanged(nameof(HasTimeoutValidationError));
            ApplyTimeoutCommand.RaiseCanExecuteChanged();
        }
    }

    public string? TimeoutValidationMessage
    {
        get
        {
            if (string.IsNullOrWhiteSpace(TimeoutInput))
            {
                return null;
            }

            if (!int.TryParse(
                    TimeoutInput.Trim(),
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out var seconds))
            {
                return "Введите целое число секунд.";
            }

            return seconds is < MinTimeoutSeconds or > MaxTimeoutSeconds
                ? $"Допустимый диапазон: {MinTimeoutSeconds}–{MaxTimeoutSeconds} с."
                : null;
        }
    }

    public bool HasTimeoutValidationError => TimeoutValidationMessage is not null;

    public string CurrentTimeoutText
    {
        get => _currentTimeoutText;
        private set => SetProperty(ref _currentTimeoutText, value);
    }

    public string CurrentDefaultText
    {
        get => _currentDefaultText;
        private set => SetProperty(ref _currentDefaultText, value);
    }

    public string CurrentMenuVisibilityText
    {
        get => _currentMenuVisibilityText;
        private set => SetProperty(ref _currentMenuVisibilityText, value);
    }

    public string CurrentPolicyText
    {
        get => _currentPolicyText;
        private set => SetProperty(ref _currentPolicyText, value);
    }

    /// <summary>Запись, к которой применяется политика меню.</summary>
    public string PolicyTargetText
    {
        get => _policyTargetText;
        private set => SetProperty(ref _policyTargetText, value);
    }

    public string LastUpdatedText
    {
        get => _lastUpdatedText;
        private set => SetProperty(ref _lastUpdatedText, value);
    }

    public BootEntryOption? SelectedDefaultEntry
    {
        get => _selectedDefaultEntry;
        set
        {
            if (SetProperty(ref _selectedDefaultEntry, value))
            {
                ApplyDefaultCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public BootMenuVisibilityOption? SelectedMenuVisibility
    {
        get => _selectedMenuVisibility;
        set
        {
            if (SetProperty(ref _selectedMenuVisibility, value))
            {
                ApplyMenuVisibilityCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public BootMenuPolicyOption? SelectedPolicy
    {
        get => _selectedPolicy;
        set
        {
            if (SetProperty(ref _selectedPolicy, value))
            {
                ApplyPolicyCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string? StatusMessage
    {
        get => _statusMessage;
        private set
        {
            if (SetProperty(ref _statusMessage, value))
            {
                OnPropertyChanged(nameof(HasStatus));
            }
        }
    }

    public bool HasStatus => !string.IsNullOrWhiteSpace(StatusMessage);

    public bool StatusIsError
    {
        get => _statusIsError;
        private set => SetProperty(ref _statusIsError, value);
    }

    private bool CanApplyTimeout =>
        CanMutate && !IsBusy && TryParseTimeout(TimeoutInput, out _);

    private bool CanApplyDefault =>
        CanMutate && !IsBusy && SelectedDefaultEntry is not null;

    private bool CanApplyMenuVisibility =>
        CanMutate && !IsBusy && SelectedMenuVisibility is not null;

    private bool CanApplyPolicy =>
        CanMutate && !IsBusy && SelectedPolicy is not null;

    public async Task RefreshAsync()
    {
        IsBusy = true;
        ClearError();
        ClearStatus();

        try
        {
            var store = await _bcdService.GetStoreAsync();
            ApplyStore(store);
        }
        catch (BcdOperationException ex) when (ex.Kind == BcdErrorKind.AccessDenied && !CanMutate)
        {
            // Без прав администратора на странице уже показан отдельный баннер.
        }
        catch (BcdOperationException ex)
        {
            ErrorMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Не удалось прочитать настройки BCD: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public override Task LoadAsync(CancellationToken cancellationToken = default)
        => RefreshAsync();

    protected override void OnIsBusyChanged() => RaiseCommandStates();

    private async Task ApplyTimeoutAsync()
    {
        if (!TryParseTimeout(TimeoutInput, out var seconds))
        {
            SetStatus(
                $"Введите целое число от {MinTimeoutSeconds} до {MaxTimeoutSeconds}.",
                isError: true);
            return;
        }

        if (_store?.TimeoutSeconds == seconds)
        {
            SetStatus($"Тайм-аут уже равен {seconds} с. Изменение не требуется.", isError: false);
            return;
        }

        var currentText = _store?.TimeoutSeconds is { } current ? $"{current} с" : "не задан";

        var confirmed = _dialogService.Confirm(
            "Изменить тайм-аут меню загрузки",
            $"Текущий тайм-аут: {currentText}.\n" +
            $"Новый тайм-аут: {seconds} с.\n\n" +
            "Перед изменением будет создан обязательный экспорт BCD.\n\n" +
            "Продолжить?",
            "Изменить тайм-аут");

        if (!confirmed)
        {
            SetStatus("Изменение тайм-аута отменено.", isError: false);
            return;
        }

        await ExecuteChangeAsync(() => _bcdService.SetTimeoutAsync(seconds));
    }

    private async Task ApplyDefaultAsync()
    {
        var selected = SelectedDefaultEntry;

        if (selected is null)
        {
            SetStatus("Выберите загрузочную запись.", isError: true);
            return;
        }

        if (selected.IsDefault)
        {
            SetStatus("Эта запись уже выбрана по умолчанию.", isError: false);
            return;
        }

        var confirmed = _dialogService.Confirm(
            "Изменить запись по умолчанию",
            $"Текущая запись: {CurrentDefaultText}.\n" +
            $"Новая запись: {selected.Description} ({selected.Identifier}).\n\n" +
            "Windows будет загружать эту запись при истечении тайм-аута меню.\n" +
            "Перед изменением будет создан обязательный экспорт BCD.\n\n" +
            "Продолжить?",
            "Назначить по умолчанию");

        if (!confirmed)
        {
            SetStatus("Изменение записи по умолчанию отменено.", isError: false);
            return;
        }

        await ExecuteChangeAsync(() => _bcdService.SetDefaultEntryAsync(selected.Identifier));
    }

    private async Task ApplyMenuVisibilityAsync()
    {
        var selected = SelectedMenuVisibility;

        if (selected is null)
        {
            SetStatus("Выберите вариант отображения меню.", isError: true);
            return;
        }

        if (_currentDisplayBootMenu == selected.Value)
        {
            SetStatus(
                selected.Value
                    ? "Меню загрузки уже отображается."
                    : "Меню загрузки уже скрыто.",
                isError: false);
            return;
        }

        var confirmed = _dialogService.Confirm(
            "Изменить отображение меню загрузки",
            $"Сейчас: {CurrentMenuVisibilityText}.\n" +
            $"После изменения: {(selected.Value ? "меню будет отображаться" : "меню будет скрыто")}.\n\n" +
            "Параметр displaybootmenu влияет на показ меню при старте.\n" +
            "Перед изменением будет создан обязательный экспорт BCD.\n\n" +
            "Продолжить?",
            selected.Value ? "Показывать меню" : "Скрыть меню");

        if (!confirmed)
        {
            SetStatus("Изменение отображения меню отменено.", isError: false);
            return;
        }

        await ExecuteChangeAsync(() => _bcdService.SetBootMenuVisibilityAsync(selected.Value));
    }

    private async Task ApplyPolicyAsync()
    {
        var selected = SelectedPolicy;

        if (selected is null)
        {
            SetStatus("Выберите политику меню загрузки.", isError: true);
            return;
        }

        if (_currentPolicy == selected.Value)
        {
            SetStatus($"Политика {selected.Title} уже установлена.", isError: false);
            return;
        }

        var confirmed = _dialogService.Confirm(
            "Изменить политику меню загрузки",
            $"Сейчас: {CurrentPolicyText}.\n" +
            $"После изменения: {selected.Title}.\n" +
            $"Применяется к: {PolicyTargetText}.\n\n" +
            "Политика Standard использует штатное меню Windows, Legacy — классическое.\n" +
            "Перед изменением будет создан обязательный экспорт BCD.\n\n" +
            "Продолжить?",
            $"Установить {selected.Title}");

        if (!confirmed)
        {
            SetStatus("Изменение политики меню отменено.", isError: false);
            return;
        }

        await ExecuteChangeAsync(() => _bcdService.SetBootMenuPolicyAsync(selected.Value));
    }

    private async Task ExecuteChangeAsync(Func<Task<BcdChangeResult>> change)
    {
        IsBusy = true;
        ClearError();
        ClearStatus();

        try
        {
            var result = await change();
            SetStatus(
                $"{result.Summary} Резервная копия: {result.BackupFilePath}",
                isError: false);

            try
            {
                var store = await _bcdService.GetStoreAsync();
                ApplyStore(store);
            }
            catch (BcdOperationException ex)
            {
                ErrorMessage =
                    $"Изменение выполнено, но не удалось перечитать BCD: {ex.Message}";
            }
        }
        catch (BcdOperationException ex)
        {
            ErrorMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Не удалось изменить настройки BCD: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ApplyStore(BcdStore store)
    {
        _store = store;

        var previousDefault = SelectedDefaultEntry?.Identifier;

        DefaultEntryOptions.Clear();
        foreach (var entry in store.Entries.Where(item => item.Kind == BcdEntryKind.BootLoader))
        {
            DefaultEntryOptions.Add(new BootEntryOption(entry));
        }

        SelectedDefaultEntry = DefaultEntryOptions.FirstOrDefault(option => option.IsDefault)
                               ?? DefaultEntryOptions.FirstOrDefault(
                                   option => string.Equals(
                                       option.Identifier,
                                       previousDefault,
                                       StringComparison.OrdinalIgnoreCase))
                               ?? DefaultEntryOptions.FirstOrDefault(option => option.IsCurrent);

        CurrentDefaultText = store.DefaultEntry is { } defaultEntry
            ? $"{defaultEntry.Description} ({defaultEntry.Identifier})"
            : "не определена";

        TimeoutInput = store.TimeoutSeconds?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        CurrentTimeoutText = store.TimeoutSeconds is { } timeout
            ? $"{timeout} с"
            : "не задан";

        _currentDisplayBootMenu = ParseDisplayBootMenu(store.DisplayBootMenuValue);
        CurrentMenuVisibilityText = _currentDisplayBootMenu switch
        {
            true => "показывается",
            false => "скрыто",
            _ => "не задано"
        };

        SelectedMenuVisibility = _currentDisplayBootMenu is { } visible
            ? MenuVisibilityOptions.FirstOrDefault(option => option.Value == visible)
            : null;

        _currentPolicy = ParsePolicy(store.BootMenuPolicyValue);
        CurrentPolicyText = _currentPolicy is { } policy
            ? policy.ToString()
            : "не задано (Windows использует Standard)";

        PolicyTargetText = store.PolicyTargetEntry is { } policyTarget
            ? $"{policyTarget.Description} ({policyTarget.Identifier})"
            : "не определена";

        SelectedPolicy = _currentPolicy is { } currentPolicy
            ? PolicyOptions.FirstOrDefault(option => option.Value == currentPolicy)
            : null;

        LastUpdatedText = DateTime.Now.ToString("HH:mm:ss");
        RaiseCommandStates();
    }

    private void SetStatus(string message, bool isError)
    {
        StatusIsError = isError;
        StatusMessage = message;
    }

    private void ClearStatus()
    {
        StatusMessage = null;
        StatusIsError = false;
    }

    private void RaiseCommandStates()
    {
        RefreshCommand.RaiseCanExecuteChanged();
        ApplyTimeoutCommand.RaiseCanExecuteChanged();
        ApplyDefaultCommand.RaiseCanExecuteChanged();
        ApplyMenuVisibilityCommand.RaiseCanExecuteChanged();
        ApplyPolicyCommand.RaiseCanExecuteChanged();
    }

    private static bool TryParseTimeout(string? value, out int seconds)
    {
        if (int.TryParse(value?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out seconds))
        {
            return seconds is >= MinTimeoutSeconds and <= MaxTimeoutSeconds;
        }

        seconds = 0;
        return false;
    }

    private static bool? ParseDisplayBootMenu(string? value)
        => value?.Trim().ToLowerInvariant() switch
        {
            "yes" or "да" => true,
            "no" or "нет" => false,
            _ => null
        };

    private static BootMenuPolicy? ParsePolicy(string? value)
        => value?.Trim().ToLowerInvariant() switch
        {
            "standard" => BootMenuPolicy.Standard,
            "legacy" => BootMenuPolicy.Legacy,
            _ => null
        };
}
