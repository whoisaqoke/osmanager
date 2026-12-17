using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using System.Windows;
using OsBootManager.Infrastructure.Mvvm;
using OsBootManager.Models.System;
using OsBootManager.Services.Abstractions;
using OsBootManager.ViewModels.Items;
using OsBootManager.ViewModels.Options;

namespace OsBootManager.ViewModels.Pages;

/// <summary>
/// Раздел «Журнал»: записи сервисов с фильтрацией по уровню и поиском,
/// сохранение видимых записей в файл и очистка журнала.
/// </summary>
public sealed class LogViewModel : PageViewModelBase
{
    private const int MaxItems = 1000;

    private readonly ILogService _logService;
    private readonly IDialogService _dialogService;
    private readonly IFileDialogService _fileDialogService;

    private readonly List<LogItemViewModel> _all = new();

    private LogLevelFilterOption _selectedLevel;
    private string _searchText = string.Empty;
    private string _lastUpdatedText = "—";
    private string? _statusMessage;
    private bool _statusIsError;

    public LogViewModel(
        ILogService logService,
        IDialogService dialogService,
        IFileDialogService fileDialogService)
    {
        _logService = logService ?? throw new ArgumentNullException(nameof(logService));
        _dialogService = dialogService ?? throw new ArgumentNullException(nameof(dialogService));
        _fileDialogService = fileDialogService ?? throw new ArgumentNullException(nameof(fileDialogService));

        LevelOptions = new[]
        {
            new LogLevelFilterOption(null, "Все уровни"),
            new LogLevelFilterOption(LogLevel.Error, "Ошибки"),
            new LogLevelFilterOption(LogLevel.Warning, "Предупреждения"),
            new LogLevelFilterOption(LogLevel.Success, "Успешные"),
            new LogLevelFilterOption(LogLevel.Info, "Информация")
        };

        _selectedLevel = LevelOptions[0];

        _logService.EntryAdded += OnEntryAdded;

        RefreshCommand = new AsyncRelayCommand(RefreshAsync, () => !IsBusy);
        ClearCommand = new AsyncRelayCommand(ClearAsync, () => !IsBusy && _all.Count > 0);
        SaveCommand = new AsyncRelayCommand(SaveAsync, () => !IsBusy && _all.Count > 0);
    }

    public override string Title => "Журнал";

    public override string Description =>
        "История операций с BCD: время, уровень, категория и результат выполнения команд.";

    public override string Icon => "\uE81C";

    public ObservableCollection<LogItemViewModel> Entries { get; } = new();

    public IReadOnlyList<LogLevelFilterOption> LevelOptions { get; }

    public AsyncRelayCommand RefreshCommand { get; }

    public AsyncRelayCommand ClearCommand { get; }

    public AsyncRelayCommand SaveCommand { get; }

    public LogLevelFilterOption SelectedLevel
    {
        get => _selectedLevel;
        set
        {
            if (value is not null && SetProperty(ref _selectedLevel, value))
            {
                ApplyFilters();
            }
        }
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value))
            {
                ApplyFilters();
            }
        }
    }

    public string SummaryText => _all.Count == 0
        ? "Записей нет"
        : $"Показано {Entries.Count} из {_all.Count}";

    public bool IsEmpty => Entries.Count == 0;

    public string EmptyStateText => _all.Count == 0
        ? "Журнал пока пуст"
        : "По фильтру ничего не найдено";

    public string EmptyStateHint => _all.Count == 0
        ? "Записи появятся здесь после чтения BCD, изменения настроек или работы с копиями."
        : "Измените уровень или поисковый запрос.";

    public string LogDirectoryText => _logService.LogDirectory;

    public string LogFileHint => $"Файл: osbm-{DateTime.Now:yyyy-MM-dd}.log";

    public string LastUpdatedText
    {
        get => _lastUpdatedText;
        private set => SetProperty(ref _lastUpdatedText, value);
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

    public override Task LoadAsync(CancellationToken cancellationToken = default)
        => RefreshAsync();

    protected override void OnIsBusyChanged()
    {
        OnPropertyChanged(nameof(IsEmpty));
        RaiseCommandStates();
    }

    private void OnEntryAdded(object? sender, LogRecord record)
    {
        var dispatcher = Application.Current?.Dispatcher;

        if (dispatcher is null || dispatcher.CheckAccess())
        {
            AddRecord(record);
            return;
        }

        dispatcher.BeginInvoke(new Action(() => AddRecord(record)));
    }

    private void AddRecord(LogRecord record)
    {
        var item = new LogItemViewModel(record);
        _all.Add(item);

        if (_all.Count > MaxItems)
        {
            _all.RemoveRange(0, _all.Count - MaxItems);
            ApplyFilters();
            return;
        }

        if (item.Matches(SearchText, SelectedLevel.Level))
        {
            Entries.Insert(0, item);
        }

        NotifyFilterState();
        RaiseCommandStates();
    }

    private Task RefreshAsync()
    {
        IsBusy = true;
        ClearError();

        try
        {
            _all.Clear();

            foreach (var record in _logService.Entries)
            {
                _all.Add(new LogItemViewModel(record));
            }

            if (_all.Count > MaxItems)
            {
                _all.RemoveRange(0, _all.Count - MaxItems);
            }

            ApplyFilters();
            LastUpdatedText = DateTime.Now.ToString("HH:mm:ss");
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Не удалось прочитать журнал: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }

        return Task.CompletedTask;
    }

    private async Task SaveAsync()
    {
        var visible = Entries.ToArray();

        if (visible.Length == 0)
        {
            SetStatus("В журнале нет записей для сохранения.", isError: true);
            return;
        }

        var suggestedName = $"osbm-journal-{DateTime.Now:yyyyMMdd-HHmmss}.log";
        var path = _fileDialogService.PickLogPath(suggestedName, _logService.LogDirectory);

        if (path is null)
        {
            SetStatus("Сохранение журнала отменено.", isError: false);
            return;
        }

        IsBusy = true;
        ClearError();
        ClearStatus();

        try
        {
            var lines = new List<string>
            {
                $"OS Boot Manager — журнал от {DateTime.Now:dd.MM.yyyy HH:mm}",
                $"Показано записей: {visible.Length} из {_all.Count}",
                new('-', 80)
            };

            foreach (var item in visible)
            {
                lines.Add(
                    $"{item.Timestamp.ToLocalTime():dd.MM.yyyy HH:mm:ss}  " +
                    $"{item.LevelText,-10}  {item.Category,-8}  {item.Message}");
            }

            await File.WriteAllLinesAsync(path, lines, new UTF8Encoding(true));
            SetStatus($"Журнал сохранён: {path}", isError: false);
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Не удалось сохранить журнал: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private Task ClearAsync()
    {
        var confirmed = _dialogService.Confirm(
            "Очистить журнал",
            $"Будут удалены все записи из окна журнала ({_all.Count}) " +
            "и из файла журнала текущего дня.\n\n" +
            "Продолжить?",
            "Очистить журнал");

        if (!confirmed)
        {
            SetStatus("Очистка журнала отменена.", isError: false);
            return Task.CompletedTask;
        }

        IsBusy = true;
        ClearError();
        ClearStatus();

        try
        {
            _logService.Clear();
            _all.Clear();
            ApplyFilters();
            SetStatus("Журнал очищен.", isError: false);
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Не удалось очистить журнал: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }

        return Task.CompletedTask;
    }

    private void ApplyFilters()
    {
        Entries.Clear();

        for (var index = _all.Count - 1; index >= 0; index--)
        {
            var item = _all[index];

            if (item.Matches(SearchText, SelectedLevel.Level))
            {
                Entries.Add(item);
            }
        }

        NotifyFilterState();
        RaiseCommandStates();
    }

    private void NotifyFilterState()
    {
        OnPropertyChanged(nameof(SummaryText));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(EmptyStateText));
        OnPropertyChanged(nameof(EmptyStateHint));
    }

    private void RaiseCommandStates()
    {
        RefreshCommand.RaiseCanExecuteChanged();
        ClearCommand.RaiseCanExecuteChanged();
        SaveCommand.RaiseCanExecuteChanged();
    }

    private void SetStatus(string message, bool isError)
    {
        StatusIsError = isError;
        StatusMessage = message;
    }

    private void ClearStatus()
    {
        StatusIsError = false;
        StatusMessage = null;
    }
}
