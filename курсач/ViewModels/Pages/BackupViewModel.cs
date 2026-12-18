using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using OsBootManager.Infrastructure.Mvvm;
using OsBootManager.Models.Bcd;
using OsBootManager.Services.Abstractions;

namespace OsBootManager.ViewModels.Pages;

/// <summary>
/// Раздел «Резервное копирование»: ручной экспорт BCD, список копий,
/// восстановление из копии и обслуживание каталога.
/// Каждый импорт подтверждается и предваряется обязательным экспортом текущего хранилища.
/// </summary>
public sealed class BackupViewModel : PageViewModelBase
{
    private readonly IBcdService _bcdService;
    private readonly IBackupService _backupService;
    private readonly IAdminService _adminService;
    private readonly IDialogService _dialogService;
    private readonly IFileDialogService _fileDialogService;

    private BcdBackupFile? _selectedBackup;
    private string _lastUpdatedText = "—";
    private string? _statusMessage;
    private bool _statusIsError;

    public BackupViewModel(
        IBcdService bcdService,
        IBackupService backupService,
        IAdminService adminService,
        IDialogService dialogService,
        IFileDialogService fileDialogService)
    {
        _bcdService = bcdService ?? throw new ArgumentNullException(nameof(bcdService));
        _backupService = backupService ?? throw new ArgumentNullException(nameof(backupService));
        _adminService = adminService ?? throw new ArgumentNullException(nameof(adminService));
        _dialogService = dialogService ?? throw new ArgumentNullException(nameof(dialogService));
        _fileDialogService = fileDialogService ?? throw new ArgumentNullException(nameof(fileDialogService));

        RefreshCommand = new AsyncRelayCommand(RefreshAsync, () => !IsBusy);
        CreateBackupCommand = new AsyncRelayCommand(CreateBackupAsync, () => CanMutate && !IsBusy);
        ExportToFileCommand = new AsyncRelayCommand(ExportToFileAsync, () => CanMutate && !IsBusy);
        ImportSelectedCommand = new AsyncRelayCommand(
            ImportSelectedAsync,
            () => CanMutate && !IsBusy && SelectedBackup is not null);
        ImportFromFileCommand = new AsyncRelayCommand(ImportFromFileAsync, () => CanMutate && !IsBusy);
        SaveSelectedAsCommand = new AsyncRelayCommand(
            SaveSelectedAsAsync,
            () => !IsBusy && SelectedBackup is not null);
        DeleteSelectedCommand = new AsyncRelayCommand(
            DeleteSelectedAsync,
            () => CanMutate && !IsBusy && SelectedBackup is not null);
        OpenFolderCommand = new RelayCommand(OpenFolder, () => !IsBusy);
    }

    public override string Title => "Резервное копирование";

    public override string Description =>
        "Экспорт, просмотр и восстановление хранилища BCD из реальных файлов bcdedit.";

    public override string Icon => "\uE74E";

    public ObservableCollection<BcdBackupFile> Backups { get; } = new();

    public AsyncRelayCommand RefreshCommand { get; }

    public AsyncRelayCommand CreateBackupCommand { get; }

    public AsyncRelayCommand ExportToFileCommand { get; }

    public AsyncRelayCommand ImportSelectedCommand { get; }

    public AsyncRelayCommand ImportFromFileCommand { get; }

    public AsyncRelayCommand SaveSelectedAsCommand { get; }

    public AsyncRelayCommand DeleteSelectedCommand { get; }

    public RelayCommand OpenFolderCommand { get; }

    public BcdBackupFile? SelectedBackup
    {
        get => _selectedBackup;
        set
        {
            if (SetProperty(ref _selectedBackup, value))
            {
                OnPropertyChanged(nameof(HasSelection));
                OnPropertyChanged(nameof(SelectedBackupPath));
                RaiseSelectionCommands();
            }
        }
    }

    public bool HasSelection => SelectedBackup is not null;

    public string SelectedBackupPath => SelectedBackup?.FilePath ?? "Файл не выбран";

    public bool CanMutate => _adminService.IsElevated;

    public string BackupDirectoryText => _backupService.BackupDirectory;

    public bool HasBackups => Backups.Count > 0;

    public bool IsEmpty => Backups.Count == 0 && !IsBusy;

    public string BackupsSummary
    {
        get
        {
            if (Backups.Count == 0)
            {
                return "Резервных копий пока нет";
            }

            var total = Backups.Sum(item => item.SizeBytes);
            var word = Plural(Backups.Count, "копия", "копии", "копий");
            return $"{Backups.Count} {word} · {FormatSize(total)}";
        }
    }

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

    private Task RefreshAsync()
    {
        IsBusy = true;
        ClearError();

        try
        {
            ReloadBackups();
        }
        catch (BcdOperationException ex)
        {
            ErrorMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Не удалось прочитать список резервных копий: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }

        return Task.CompletedTask;
    }

    private async Task CreateBackupAsync()
    {
        IsBusy = true;
        ClearError();
        ClearStatus();

        try
        {
            var result = await _bcdService.CreateBackupAsync();
            SetStatus($"{result.Summary} Файл: {result.BackupFilePath}", isError: false);
            ReloadBackups();
        }
        catch (BcdOperationException ex)
        {
            ErrorMessage = ex.Message;
            ReloadBackups();
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Не удалось создать резервную копию: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ExportToFileAsync()
    {
        var suggestedName = $"bcd-backup-{DateTime.Now:yyyyMMdd-HHmmss}.bcd";
        var destination = _fileDialogService.PickExportPath(
            suggestedName,
            _backupService.BackupDirectory);

        if (destination is null)
        {
            SetStatus("Сохранение резервной копии отменено.", isError: false);
            return;
        }

        IsBusy = true;
        ClearError();
        ClearStatus();

        try
        {
            var result = await _bcdService.CreateBackupAsync(destination);
            SetStatus($"{result.Summary} Файл: {result.BackupFilePath}", isError: false);
            ReloadBackups();
        }
        catch (BcdOperationException ex)
        {
            ErrorMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Не удалось сохранить резервную копию: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private Task ImportSelectedAsync()
        => SelectedBackup is { } backup
            ? ImportAsync(backup.FilePath)
            : Task.CompletedTask;

    private async Task ImportFromFileAsync()
    {
        var source = _fileDialogService.PickBackupFileToImport(_backupService.BackupDirectory);

        if (source is null)
        {
            SetStatus("Импорт отменён: файл не выбран.", isError: false);
            return;
        }

        await ImportAsync(source);
    }

    private async Task ImportAsync(string sourcePath)
    {
        var fileName = Path.GetFileName(sourcePath);

        var confirmed = _dialogService.Confirm(
            "Восстановить хранилище BCD",
            "Хранилище BCD будет заменено данными из файла:\n" +
            $"{sourcePath}\n\n" +
            "Перед импортом автоматически создаётся резервная копия текущего хранилища.\n" +
            "Импорт влияет на загрузку системы: несовместимая копия может сделать Windows незагружаемой.\n\n" +
            "Продолжить?",
            "Заменить BCD");

        if (!confirmed)
        {
            SetStatus($"Импорт «{fileName}» отменён.", isError: false);
            return;
        }

        IsBusy = true;
        ClearError();
        ClearStatus();

        try
        {
            var result = await _bcdService.ImportStoreAsync(sourcePath);

            SetStatus(
                $"{result.Summary} Копия до импорта: {result.PreImportBackupPath}. " +
                "Изменения вступят в силу после перезагрузки.",
                isError: false);

            ReloadBackups();
        }
        catch (BcdOperationException ex)
        {
            ErrorMessage = ex.Message;
            ReloadBackups();
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Не удалось восстановить BCD из копии: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task SaveSelectedAsAsync()
    {
        if (SelectedBackup is not { } backup)
        {
            return;
        }

        var destination = _fileDialogService.PickExportPath(
            backup.FileName,
            _backupService.BackupDirectory);

        if (destination is null)
        {
            SetStatus("Сохранение копии отменено.", isError: false);
            return;
        }

        IsBusy = true;
        ClearError();
        ClearStatus();

        try
        {
            _backupService.SaveCopy(backup, destination);
            SetStatus($"Копия «{backup.FileName}» сохранена: {destination}", isError: false);
        }
        catch (BcdOperationException ex)
        {
            ErrorMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Не удалось сохранить копию: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task DeleteSelectedAsync()
    {
        if (SelectedBackup is not { } backup)
        {
            return;
        }

        var confirmed = _dialogService.Confirm(
            "Удалить резервную копию",
            "Файл будет удалён без возможности восстановления:\n" +
            $"{backup.FileName}\n" +
            $"{backup.CreatedText} · {backup.SizeText}\n\n" +
            "Продолжить?",
            "Удалить файл");

        if (!confirmed)
        {
            SetStatus("Удаление резервной копии отменено.", isError: false);
            return;
        }

        IsBusy = true;
        ClearError();
        ClearStatus();

        try
        {
            _backupService.DeleteBackup(backup);
            SetStatus($"Резервная копия «{backup.FileName}» удалена.", isError: false);
            ReloadBackups();
        }
        catch (BcdOperationException ex)
        {
            ErrorMessage = ex.Message;
            ReloadBackups();
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Не удалось удалить резервную копию: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void OpenFolder()
    {
        ClearError();

        try
        {
            _backupService.OpenBackupFolder();
        }
        catch (BcdOperationException ex)
        {
            ErrorMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Не удалось открыть каталог копий: {ex.Message}";
        }
    }

    private void ReloadBackups()
    {
        var previousPath = SelectedBackup?.FilePath;
        var items = _backupService.GetBackups();

        Backups.Clear();

        foreach (var item in items)
        {
            Backups.Add(item);
        }

        SelectedBackup = previousPath is null
            ? Backups.FirstOrDefault()
            : Backups.FirstOrDefault(item =>
                string.Equals(item.FilePath, previousPath, StringComparison.OrdinalIgnoreCase))
              ?? Backups.FirstOrDefault();

        LastUpdatedText = DateTime.Now.ToString("HH:mm:ss", CultureInfo.CurrentCulture);

        OnPropertyChanged(nameof(HasBackups));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(BackupsSummary));
    }

    private void RaiseSelectionCommands()
    {
        ImportSelectedCommand.RaiseCanExecuteChanged();
        SaveSelectedAsCommand.RaiseCanExecuteChanged();
        DeleteSelectedCommand.RaiseCanExecuteChanged();
    }

    private void RaiseCommandStates()
    {
        RefreshCommand.RaiseCanExecuteChanged();
        CreateBackupCommand.RaiseCanExecuteChanged();
        ExportToFileCommand.RaiseCanExecuteChanged();
        ImportSelectedCommand.RaiseCanExecuteChanged();
        ImportFromFileCommand.RaiseCanExecuteChanged();
        SaveSelectedAsCommand.RaiseCanExecuteChanged();
        DeleteSelectedCommand.RaiseCanExecuteChanged();
        OpenFolderCommand.RaiseCanExecuteChanged();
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

    private static string FormatSize(long sizeBytes) => sizeBytes switch
    {
        >= 1024 * 1024 => $"{sizeBytes / 1024d / 1024d:0.0} МБ",
        >= 1024 => $"{sizeBytes / 1024d:0} КБ",
        _ => $"{sizeBytes} Б"
    };

    private static string Plural(int count, string one, string few, string many)
    {
        var mod100 = count % 100;

        if (mod100 is >= 11 and <= 14)
        {
            return many;
        }

        return (count % 10) switch
        {
            1 => one,
            2 or 3 or 4 => few,
            _ => many
        };
    }
}
