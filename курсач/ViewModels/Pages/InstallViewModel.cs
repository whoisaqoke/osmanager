using System.Collections.ObjectModel;
using System.IO;
using OsBootManager.Infrastructure.Formatting;
using OsBootManager.Infrastructure.Mvvm;
using OsBootManager.Infrastructure.Storage;
using OsBootManager.Models.Bcd;
using OsBootManager.Models.Install;
using OsBootManager.Services.Abstractions;
using OsBootManager.ViewModels.Items;
using OsBootManager.ViewModels.Options;

namespace OsBootManager.ViewModels.Pages;

/// <summary>
/// Раздел «Установка без носителя». Два независимых режима:
/// копия ISO + запись BCD, которая грузит WinPE с setup.exe,
/// и применение образа на пустой раздел через DISM + bcdboot.
/// </summary>
public sealed class InstallViewModel : PageViewModelBase
{
    private const string EntryTitle = "Установка Windows (без носителя)";

    private readonly IWinPeInstallService _installService;
    private readonly IImageApplyService _applyService;
    private readonly IBcdService _bcdService;
    private readonly IAdminService _adminService;
    private readonly IDialogService _dialogService;
    private readonly IFileDialogService _fileDialogService;

    private CancellationTokenSource? _operationCts;
    private WinPeImageInfo? _image;
    private ImageApplyInspection? _applyInspection;
    private VolumeOption? _selectedVolume;
    private VolumeOption? _selectedTargetVolume;
    private WimEditionOption? _selectedEdition;
    private WinPeEntryItemViewModel? _selectedEntry;
    private InstallModeOption _selectedMode;
    private InstallMode _mode = InstallMode.Standard;
    private string _isoPath = string.Empty;
    private string _progressStage = string.Empty;
    private string _lastUpdatedText = "—";
    private int _progressPercent;
    private bool _isProgressVisible;
    private string? _statusMessage;
    private bool _statusIsError;

    public InstallViewModel(
        IWinPeInstallService installService,
        IImageApplyService applyService,
        IBcdService bcdService,
        IAdminService adminService,
        IDialogService dialogService,
        IFileDialogService fileDialogService)
    {
        _installService = installService ?? throw new ArgumentNullException(nameof(installService));
        _applyService = applyService ?? throw new ArgumentNullException(nameof(applyService));
        _bcdService = bcdService ?? throw new ArgumentNullException(nameof(bcdService));
        _adminService = adminService ?? throw new ArgumentNullException(nameof(adminService));
        _dialogService = dialogService ?? throw new ArgumentNullException(nameof(dialogService));
        _fileDialogService = fileDialogService ?? throw new ArgumentNullException(nameof(fileDialogService));

        Modes = new ObservableCollection<InstallModeOption>
        {
            new(
                InstallMode.Apply,
                "Применить образ (DISM)",
                "Образ распаковывается на пустой раздел без setup.exe: работает там, где установщик не видит диск."),
            new(
                InstallMode.Standard,
                "Установщик Windows (setup.exe)",
                "Копия ISO на диск и запись BCD: после перезагрузки загружается WinPE и запускается обычный установщик.")
        };

        _mode = InstallMode.Apply;
        _selectedMode = Modes[0];

        BrowseIsoCommand = new RelayCommand(BrowseIso, () => !IsBusy);
        PrepareCommand = new AsyncRelayCommand(PrepareAsync, () => CanPrepare);
        ApplyCommand = new AsyncRelayCommand(ApplyImageAsync, () => CanApply);
        CancelCommand = new RelayCommand(
            CancelOperation,
            () => _operationCts is { IsCancellationRequested: false });
        RemoveEntryCommand = new AsyncRelayCommand(RemoveEntryAsync, () => CanRemoveEntry);
        RefreshCommand = new AsyncRelayCommand(RefreshAsync, () => !IsBusy);
        RefreshVolumesCommand = new RelayCommand(RefreshVolumes, () => !IsBusy);
    }

    public override string Title => "Установка без носителя";

    public override string Description =>
        "Два режима: установщик Windows через WinPE из ramdisk или распаковка образа на пустой раздел.";

    public override string Icon => "\uE896";

    public ObservableCollection<InstallModeOption> Modes { get; }

    /// <summary>Тома, на которые копируется содержимое ISO (режим setup.exe).</summary>
    public ObservableCollection<VolumeOption> Volumes { get; } = new();

    /// <summary>Пустые разделы, на которые можно применить образ (режим DISM).</summary>
    public ObservableCollection<VolumeOption> TargetVolumes { get; } = new();

    public ObservableCollection<WimEditionOption> Editions { get; } = new();

    public ObservableCollection<WinPeEntryItemViewModel> Entries { get; } = new();

    public RelayCommand BrowseIsoCommand { get; }

    public AsyncRelayCommand PrepareCommand { get; }

    public AsyncRelayCommand ApplyCommand { get; }

    public RelayCommand CancelCommand { get; }

    public AsyncRelayCommand RemoveEntryCommand { get; }

    public AsyncRelayCommand RefreshCommand { get; }

    public RelayCommand RefreshVolumesCommand { get; }

    public bool CanMutate => _adminService.IsElevated;

    public InstallModeOption SelectedMode
    {
        get => _selectedMode;
        set
        {
            if (value is null || !SetProperty(ref _selectedMode, value))
            {
                return;
            }

            SwitchMode(value.Mode);
        }
    }

    public bool IsStandardMode => _mode == InstallMode.Standard;

    public bool IsApplyMode => _mode == InstallMode.Apply;

    public string ModeHint => IsApplyMode
        ? "Образ распаковывается DISM на подготовленный пустой раздел. Установщик и WinPE не используются — " +
          "поэтому не важно, видит ли setup.exe диск. Текущая Windows не изменяется."
        : "Содержимое ISO копируется на диск, в BCD добавляется запись, которая грузит WinPE. " +
          "Установщик запускается после перезагрузки.";

    public string WarningText => IsApplyMode
        ? "Применение образа перезаписывает выбранный раздел целиком: всё, что на нём есть, будет потеряно. " +
          "Текущая Windows и другие разделы не затрагиваются. Нужен пустой NTFS-раздел без BitLocker " +
          "и свободное место под распакованную систему (обычно 20–30 ГБ). " +
          "Загрузочная запись создаётся bcdboot, перед этим автоматически делается резервная копия BCD."
        : "Раздел запускает настоящий установщик Windows из ISO без загрузочного носителя. " +
          "В установщике можно удалить разделы и отформатировать диск — данные будут потеряны. " +
          "Перед подготовкой сделайте резервную копию BCD и сохраните важные файлы. " +
          "Приложение не выполняет установку само: оно только готовит образ и добавляет запись в меню загрузки.";

    public string StepTwoTitle => IsApplyMode
        ? "Шаг 2 · Раздел и редакция Windows"
        : "Шаг 2 · Куда скопировать файлы";

    public string HowItWorksText => IsApplyMode
        ? "Как это работает:\n" +
          "1. Выберите раздел, который отдали под новую систему, и редакцию Windows из образа.\n" +
          "2. DISM распакует образ на раздел, bcdboot создаст загрузочные файлы и запись в меню.\n" +
          "3. Перезагрузитесь: при первой загрузке Windows предложит выбрать язык и создать пользователя.\n" +
          "4. Работающая Windows остаётся на месте — удалить её можно позже через установщик или вручную."
        : "Как это работает:\n" +
          "1. Содержимое ISO копируется в OSBootManager\\Setup на выбранном томе.\n" +
          "2. В boot.wim добавляется автозапуск установщика, в BCD появляется запись «Установка Windows (без носителя)».\n" +
          "3. После перезагрузки выберите эту запись в меню загрузки: WinPE сам найдёт образ и запустит setup.exe.\n" +
          "4. После установки удалите запись и файлы кнопкой выше — они больше не нужны.";

    public string IsoPath
    {
        get => _isoPath;
        private set => SetProperty(ref _isoPath, value);
    }

    public bool HasImage => IsApplyMode ? _applyInspection is not null : _image is not null;

    public string ImageTitle => IsApplyMode
        ? _applyInspection?.FileName ?? "Образ не выбран"
        : _image?.FileName ?? "Образ не выбран";

    public string ImageDetails => IsApplyMode ? BuildApplyDetails() : BuildStandardDetails();

    public VolumeOption? SelectedVolume
    {
        get => _selectedVolume;
        set
        {
            if (!SetProperty(ref _selectedVolume, value))
            {
                return;
            }

            OnPropertyChanged(nameof(TargetSpaceText));
            OnPropertyChanged(nameof(HasEnoughSpace));
            OnPropertyChanged(nameof(HasNotEnoughSpace));
            RaiseCommandStates();
        }
    }

    public string TargetSpaceText
    {
        get
        {
            if (SelectedVolume is null)
            {
                return "Локальный том не выбран.";
            }

            var free = $"Свободно: {SizeFormatter.Format(SelectedVolume.FreeBytes)}";

            return _image is null
                ? free
                : $"{free} · нужно: {SizeFormatter.Format(_image.RequiredFreeBytes)}";
        }
    }

    public bool HasEnoughSpace =>
        _image is not null
        && SelectedVolume is not null
        && SelectedVolume.FreeBytes >= _image.RequiredFreeBytes;

    public bool HasNotEnoughSpace =>
        _image is not null && SelectedVolume is not null && !HasEnoughSpace;

    public bool CanPrepare => CanMutate && IsStandardMode && HasImage && HasEnoughSpace && !IsBusy;

    public VolumeOption? SelectedTargetVolume
    {
        get => _selectedTargetVolume;
        set
        {
            if (!SetProperty(ref _selectedTargetVolume, value))
            {
                return;
            }

            OnPropertyChanged(nameof(ApplySpaceText));
            OnPropertyChanged(nameof(HasEnoughApplySpace));
            OnPropertyChanged(nameof(HasNotEnoughApplySpace));
            RaiseCommandStates();
        }
    }

    public string ApplySpaceText
    {
        get
        {
            if (SelectedTargetVolume is null)
            {
                return "Пустой раздел не выбран. Создайте его в «Управлении дисками» и обновите список.";
            }

            var free = $"Свободно: {SizeFormatter.Format(SelectedTargetVolume.FreeBytes)}";

            return _applyInspection is null
                ? free
                : $"{free} · нужно: {SizeFormatter.Format(_applyInspection.RequiredFreeBytes)}";
        }
    }

    public bool HasEnoughApplySpace =>
        _applyInspection is not null
        && SelectedTargetVolume is not null
        && SelectedTargetVolume.FreeBytes >= _applyInspection.RequiredFreeBytes;

    public bool HasNotEnoughApplySpace =>
        _applyInspection is not null && SelectedTargetVolume is not null && !HasEnoughApplySpace;

    public WimEditionOption? SelectedEdition
    {
        get => _selectedEdition;
        set
        {
            if (SetProperty(ref _selectedEdition, value))
            {
                RaiseCommandStates();
            }
        }
    }

    public bool HasEditions => Editions.Count > 0;

    public bool CanApply =>
        CanMutate
        && IsApplyMode
        && _applyInspection is not null
        && SelectedEdition is not null
        && HasEnoughApplySpace
        && !IsBusy;

    public WinPeEntryItemViewModel? SelectedEntry
    {
        get => _selectedEntry;
        set
        {
            if (!SetProperty(ref _selectedEntry, value))
            {
                return;
            }

            OnPropertyChanged(nameof(HasSelection));
            RaiseCommandStates();
        }
    }

    public bool HasSelection => SelectedEntry is not null;

    public bool HasEntries => Entries.Count > 0;

    public bool CanRemoveEntry => CanMutate && HasSelection && !IsBusy;

    public bool IsProgressVisible
    {
        get => _isProgressVisible;
        private set => SetProperty(ref _isProgressVisible, value);
    }

    public int ProgressPercent
    {
        get => _progressPercent;
        private set => SetProperty(ref _progressPercent, value);
    }

    public string ProgressStage
    {
        get => _progressStage;
        private set => SetProperty(ref _progressStage, value);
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

    public string LastUpdatedText
    {
        get => _lastUpdatedText;
        private set => SetProperty(ref _lastUpdatedText, value);
    }

    public override async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        LoadVolumes();
        LoadTargetVolumes();
        await RefreshAsync().ConfigureAwait(true);
    }

    /// <summary>Принимает файл, перетащенный в окно приложения.</summary>
    public void AcceptIsoFile(string path)
    {
        if (IsBusy || string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        _ = LoadIsoAsync(path.Trim('"', ' '));
    }

    public async Task RefreshAsync()
    {
        await RefreshEntriesAsync().ConfigureAwait(true);
    }

    private void BrowseIso()
    {
        var path = _fileDialogService.PickIsoFile();

        if (!string.IsNullOrWhiteSpace(path))
        {
            _ = LoadIsoAsync(path);
        }
    }

    private async Task LoadIsoAsync(string path)
    {
        ClearStatus();
        IsoPath = path;
        ResetInspections();

        if (IsApplyMode)
        {
            LoadTargetVolumes();
        }

        IsBusy = true;

        try
        {
            if (IsApplyMode)
            {
                var inspection = await _applyService.InspectAsync(path).ConfigureAwait(true);
                SetInspection(inspection);
            }
            else
            {
                var image = await _installService.InspectAsync(path).ConfigureAwait(true);
                ApplyImage(image);
            }
        }
        catch (BcdOperationException ex)
        {
            SetStatus(ex.Message, isError: true);
        }
        catch (Exception ex)
        {
            SetStatus($"Не удалось прочитать образ: {ex.Message}", isError: true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task PrepareAsync()
    {
        if (_image is null || SelectedVolume is null)
        {
            return;
        }

        var message =
            $"Образ «{_image.FileName}» будет скопирован на {SelectedVolume.DriveLetter} " +
            $"(нужно {SizeFormatter.Format(_image.RequiredFreeBytes)}) и добавлен в меню загрузки " +
            $"как «{EntryTitle}».\n\n" +
            "После подготовки можно перезагрузиться и запустить установщик Windows без флешки. " +
            "Установщик умеет удалять разделы и форматировать диски: данные могут быть потеряны.\n\n" +
            "Продолжить?";

        if (!_dialogService.Confirm("Подготовка установщика без носителя", message, "Подготовить"))
        {
            return;
        }

        ClearStatus();
        _operationCts = new CancellationTokenSource();
        IsBusy = true;
        IsProgressVisible = true;
        ProgressPercent = 0;
        ProgressStage = "Подготовка…";

        var progress = new Progress<InstallProgress>(OnProgress);

        try
        {
            var result = await _installService
                .PrepareAsync(_image.IsoPath, SelectedVolume.DriveLetter, progress, _operationCts.Token)
                .ConfigureAwait(true);

            SetStatus(
                $"{result.Summary} Перезагрузите компьютер и выберите «{EntryTitle}» в меню загрузки. " +
                $"Резервная копия BCD: {result.BackupFilePath}",
                isError: false);

            await RefreshEntriesAsync().ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            SetStatus("Подготовка отменена. Скопированные файлы удалены.", isError: true);
        }
        catch (BcdOperationException ex)
        {
            SetStatus(ex.Message, isError: true);
        }
        catch (Exception ex)
        {
            SetStatus($"Не удалось подготовить установщик: {ex.Message}", isError: true);
        }
        finally
        {
            _operationCts.Dispose();
            _operationCts = null;
            IsBusy = false;
            IsProgressVisible = false;
        }
    }

    private async Task ApplyImageAsync()
    {
        if (_applyInspection is not { } inspection
            || SelectedTargetVolume is not { } target
            || SelectedEdition is not { } edition)
        {
            return;
        }

        var message =
            $"Редакция «{edition.Name}» будет распакована на раздел {target.DriveLetter} " +
            $"(свободно {SizeFormatter.Format(target.FreeBytes)}).\n\n" +
            "Содержимое раздела будет перезаписано — он должен быть пустым. " +
            "Текущая Windows и остальные разделы не изменяются. Раздел не должен быть зашифрован BitLocker.\n\n" +
            "После применения в меню загрузки появится новая запись, а при первой загрузке Windows " +
            "предложит выбрать язык и создать пользователя.\n\n" +
            "Продолжить?";

        if (!_dialogService.Confirm("Применение образа Windows", message, "Применить"))
        {
            return;
        }

        ClearStatus();
        _operationCts = new CancellationTokenSource();
        IsBusy = true;
        IsProgressVisible = true;
        ProgressPercent = 0;
        ProgressStage = "Подготовка…";

        var progress = new Progress<InstallProgress>(OnProgress);

        try
        {
            var result = await _applyService
                .ApplyAsync(
                    inspection.IsoPath,
                    target.DriveLetter,
                    edition.Index,
                    progress,
                    _operationCts.Token)
                .ConfigureAwait(true);

            SetStatus(
                $"{result.Summary} Перезагрузите компьютер и выберите новую запись. " +
                $"Резервная копия BCD: {result.BackupFilePath}",
                isError: false);

            LoadVolumes();
            LoadTargetVolumes();
            await RefreshEntriesAsync().ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            SetStatus(
                "Применение отменено. На разделе могли остаться частично записанные файлы — " +
                "отформатируйте его перед повторной попыткой.",
                isError: true);
        }
        catch (BcdOperationException ex)
        {
            SetStatus(ex.Message, isError: true);
        }
        catch (Exception ex)
        {
            SetStatus($"Не удалось применить образ: {ex.Message}", isError: true);
        }
        finally
        {
            _operationCts.Dispose();
            _operationCts = null;
            IsBusy = false;
            IsProgressVisible = false;
        }
    }

    private async Task RemoveEntryAsync()
    {
        if (SelectedEntry is not { } entry)
        {
            return;
        }

        var message =
            $"Запись «{entry.Description}» будет удалена из меню загрузки, " +
            "а скопированные файлы установщика — с диска.\n\n" +
            "Установленная система и её файлы не затрагиваются. Продолжить?";

        if (!_dialogService.Confirm("Удаление установщика без носителя", message, "Удалить"))
        {
            return;
        }

        ClearStatus();
        _operationCts = new CancellationTokenSource();
        IsBusy = true;
        IsProgressVisible = true;
        ProgressPercent = 0;
        ProgressStage = "Удаление…";

        var progress = new Progress<InstallProgress>(OnProgress);

        try
        {
            var result = await _installService
                .RemoveAsync(entry.Identifier, entry.Device, progress, _operationCts.Token)
                .ConfigureAwait(true);

            SetStatus(result.Summary, isError: false);
            await RefreshEntriesAsync().ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            SetStatus("Удаление отменено.", isError: true);
        }
        catch (BcdOperationException ex)
        {
            SetStatus(ex.Message, isError: true);
        }
        catch (Exception ex)
        {
            SetStatus($"Не удалось удалить установщик: {ex.Message}", isError: true);
        }
        finally
        {
            _operationCts.Dispose();
            _operationCts = null;
            IsBusy = false;
            IsProgressVisible = false;
        }
    }

    private void CancelOperation() => _operationCts?.Cancel();

    private void RefreshVolumes()
    {
        LoadVolumes();
        LoadTargetVolumes();
        OnPropertyChanged(nameof(ImageDetails));
    }

    private void OnProgress(InstallProgress progress)
    {
        ProgressPercent = Math.Clamp(progress.Percent, 0, 100);
        ProgressStage = progress.Stage;
    }

    private async Task RefreshEntriesAsync()
    {
        try
        {
            var store = await _bcdService.GetStoreAsync().ConfigureAwait(true);

            var items = store.Entries
                .Where(entry => entry.Device is { } device
                                && device.StartsWith("ramdisk=", StringComparison.OrdinalIgnoreCase)
                                && device.Contains(@"\OSBootManager\Setup\", StringComparison.OrdinalIgnoreCase))
                .Select(entry => new WinPeEntryItemViewModel(entry))
                .ToList();

            Entries.Clear();

            foreach (var item in items)
            {
                Entries.Add(item);
            }

            SelectedEntry = Entries.FirstOrDefault();
            LastUpdatedText = DateTime.Now.ToString("HH:mm:ss", System.Globalization.CultureInfo.CurrentCulture);

            OnPropertyChanged(nameof(HasEntries));
        }
        catch (BcdOperationException ex) when (ex.Kind == BcdErrorKind.AccessDenied)
        {
            // Без прав администратора список записей недоступен — об этом сообщает баннер.
        }
        catch (BcdOperationException ex)
        {
            SetStatus(ex.Message, isError: true);
        }
        catch (Exception ex)
        {
            SetStatus($"Не удалось прочитать список записей: {ex.Message}", isError: true);
        }
    }

    private void LoadVolumes()
    {
        var previous = SelectedVolume?.DriveLetter;
        Volumes.Clear();

        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.DriveType != DriveType.Fixed || !drive.IsReady)
                {
                    continue;
                }

                if (!drive.DriveFormat.Equals("NTFS", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                Volumes.Add(new VolumeOption(drive.Name[..2], drive.VolumeLabel, drive.AvailableFreeSpace));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                // Том мог отключиться между перечислением и чтением свойств.
            }
        }

        var systemRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";

        SelectedVolume = Volumes.FirstOrDefault(
                              volume => volume.DriveLetter.Equals(systemRoot[..2], StringComparison.OrdinalIgnoreCase))
                          ?? Volumes.FirstOrDefault(
                              volume => volume.DriveLetter.Equals(previous, StringComparison.OrdinalIgnoreCase))
                          ?? Volumes.FirstOrDefault();
    }

    /// <summary>
    /// Список разделов для применения образа: внутренние NTFS-тома, кроме системного
    /// и тех, где уже установлена Windows. Пустота проверяется в сервисе перед записью.
    /// </summary>
    private void LoadTargetVolumes()
    {
        var previous = SelectedTargetVolume?.DriveLetter;
        TargetVolumes.Clear();

        var systemRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";

        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.DriveType != DriveType.Fixed || !drive.IsReady)
                {
                    continue;
                }

                if (!drive.DriveFormat.Equals("NTFS", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (drive.Name.Equals(systemRoot, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (InstallTargetScanner.ContainsWindows(drive.Name))
                {
                    continue;
                }

                if (InstallTargetScanner.FindUnexpectedRootEntries(drive.Name).Count > 0)
                {
                    continue;
                }

                TargetVolumes.Add(new VolumeOption(drive.Name[..2], drive.VolumeLabel, drive.AvailableFreeSpace));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                // Том мог отключиться между перечислением и чтением свойств.
            }
        }

        SelectedTargetVolume =
            TargetVolumes.FirstOrDefault(
                volume => volume.DriveLetter.Equals(previous, StringComparison.OrdinalIgnoreCase))
            ?? TargetVolumes.OrderByDescending(volume => volume.FreeBytes).FirstOrDefault();

        OnPropertyChanged(nameof(HasEditions));
    }

    private void SwitchMode(InstallMode mode)
    {
        if (_mode == mode)
        {
            return;
        }

        _mode = mode;
        ResetInspections();
        ClearStatus();

        OnPropertyChanged(nameof(IsStandardMode));
        OnPropertyChanged(nameof(IsApplyMode));
        OnPropertyChanged(nameof(ModeHint));
        OnPropertyChanged(nameof(WarningText));
        OnPropertyChanged(nameof(StepTwoTitle));
        OnPropertyChanged(nameof(HowItWorksText));
        OnPropertyChanged(nameof(ImageTitle));
        OnPropertyChanged(nameof(ImageDetails));
        OnPropertyChanged(nameof(HasImage));

        RaiseCommandStates();

        if (!string.IsNullOrWhiteSpace(IsoPath) && !IsBusy)
        {
            _ = LoadIsoAsync(IsoPath);
        }
    }

    private string BuildStandardDetails()
    {
        return _image is null
            ? "Поддерживаются установочные образы Windows (.iso). Содержимое копируется на выбранный том."
            : $"Размер образа: {SizeFormatter.Format(_image.IsoSizeBytes)} · " +
              $"файлов: {_image.FileCount} · " +
              $"нужно на диске: {SizeFormatter.Format(_image.RequiredFreeBytes)}";
    }

    private string BuildApplyDetails()
    {
        return _applyInspection is null
            ? "Выберите ISO-образ Windows 10/11: редакции читаются через DISM."
            : $"Файл образа: {_applyInspection.WimFileName} · " +
              $"редакций: {_applyInspection.Editions.Count} · " +
              $"нужно на разделе: {SizeFormatter.Format(_applyInspection.RequiredFreeBytes)}";
    }

    private void ResetInspections()
    {
        _image = null;
        _applyInspection = null;
        Editions.Clear();
        SelectedEdition = null;

        OnPropertyChanged(nameof(HasImage));
        OnPropertyChanged(nameof(ImageTitle));
        OnPropertyChanged(nameof(ImageDetails));
        OnPropertyChanged(nameof(TargetSpaceText));
        OnPropertyChanged(nameof(HasEnoughSpace));
        OnPropertyChanged(nameof(HasNotEnoughSpace));
        OnPropertyChanged(nameof(ApplySpaceText));
        OnPropertyChanged(nameof(HasEnoughApplySpace));
        OnPropertyChanged(nameof(HasNotEnoughApplySpace));
        OnPropertyChanged(nameof(HasEditions));
        RaiseCommandStates();
    }

    private void ApplyImage(WinPeImageInfo? image)
    {
        _image = image;

        if (image is not null)
        {
            IsoPath = image.IsoPath;
        }

        OnPropertyChanged(nameof(HasImage));
        OnPropertyChanged(nameof(ImageTitle));
        OnPropertyChanged(nameof(ImageDetails));
        OnPropertyChanged(nameof(TargetSpaceText));
        OnPropertyChanged(nameof(HasEnoughSpace));
        OnPropertyChanged(nameof(HasNotEnoughSpace));
        RaiseCommandStates();
    }

    private void SetInspection(ImageApplyInspection? inspection)
    {
        _applyInspection = inspection;
        Editions.Clear();

        if (inspection is not null)
        {
            IsoPath = inspection.IsoPath;

            foreach (var edition in inspection.Editions)
            {
                Editions.Add(new WimEditionOption(edition));
            }
        }

        SelectedEdition = Editions.FirstOrDefault();

        OnPropertyChanged(nameof(HasImage));
        OnPropertyChanged(nameof(ImageTitle));
        OnPropertyChanged(nameof(ImageDetails));
        OnPropertyChanged(nameof(ApplySpaceText));
        OnPropertyChanged(nameof(HasEnoughApplySpace));
        OnPropertyChanged(nameof(HasNotEnoughApplySpace));
        OnPropertyChanged(nameof(HasEditions));
        RaiseCommandStates();
    }

    private void SetStatus(string message, bool isError)
    {
        StatusMessage = message;
        StatusIsError = isError;
    }

    private void ClearStatus()
    {
        StatusMessage = null;
        StatusIsError = false;
    }

    protected override void OnIsBusyChanged() => RaiseCommandStates();

    private void RaiseCommandStates()
    {
        OnPropertyChanged(nameof(CanPrepare));
        OnPropertyChanged(nameof(CanApply));
        OnPropertyChanged(nameof(CanRemoveEntry));

        BrowseIsoCommand.RaiseCanExecuteChanged();
        PrepareCommand.RaiseCanExecuteChanged();
        ApplyCommand.RaiseCanExecuteChanged();
        CancelCommand.RaiseCanExecuteChanged();
        RemoveEntryCommand.RaiseCanExecuteChanged();
        RefreshCommand.RaiseCanExecuteChanged();
        RefreshVolumesCommand.RaiseCanExecuteChanged();
    }
}
