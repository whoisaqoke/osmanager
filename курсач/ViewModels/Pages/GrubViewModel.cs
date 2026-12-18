using System.Collections.ObjectModel;
using OsBootManager.Infrastructure.Mvvm;
using OsBootManager.Models.Bcd;
using OsBootManager.Models.Grub;
using OsBootManager.Services.Abstractions;
using OsBootManager.ViewModels.Items;

namespace OsBootManager.ViewModels.Pages;

/// <summary>
/// Раздел «Другие системы»: найденные загрузчики GRUB/Linux и системы,
/// которые они обслуживают. Только просмотр — записи в BCD не добавляются.
/// </summary>
public sealed class GrubViewModel : PageViewModelBase
{
    private readonly IGrubDetectionService _detectionService;

    private readonly List<GrubLoaderItemViewModel> _allLoaders = new();

    private GrubLoaderItemViewModel? _selectedLoader;
    private string _summaryText = "Поиск GRUB ещё не выполнялся.";
    private string? _noteText;
    private string _lastUpdatedText = "—";
    private bool _showStale;

    public GrubViewModel(IGrubDetectionService detectionService)
    {
        _detectionService = detectionService
            ?? throw new ArgumentNullException(nameof(detectionService));

        RefreshCommand = new AsyncRelayCommand(RefreshAsync, () => !IsBusy);
    }

    public override string Title => "Другие системы";

    public override string Description =>
        "Обнаруженные загрузчики GRUB и системы Linux. Только просмотр.";

    public override string Icon => "\uE8D7";

    public ObservableCollection<GrubLoaderItemViewModel> Loaders { get; } = new();

    public AsyncRelayCommand RefreshCommand { get; }

    public bool HasLoaders => Loaders.Count > 0;

    /// <summary>Устаревшие записи (файл не найден) по умолчанию скрыты.</summary>
    public bool ShowStale
    {
        get => _showStale;
        set
        {
            if (SetProperty(ref _showStale, value))
            {
                RebuildVisibleLoaders();
            }
        }
    }

    public int StaleCount => _allLoaders.Count(loader => loader.IsStale);

    public bool HasStale => StaleCount > 0;

    public string StaleToggleText => $"Показывать устаревшие записи ({StaleCount})";

    public string SummaryText
    {
        get => _summaryText;
        private set => SetProperty(ref _summaryText, value);
    }

    public string? NoteText
    {
        get => _noteText;
        private set
        {
            if (SetProperty(ref _noteText, value))
            {
                OnPropertyChanged(nameof(HasNote));
            }
        }
    }

    public bool HasNote => !string.IsNullOrWhiteSpace(NoteText);

    public string LastUpdatedText
    {
        get => _lastUpdatedText;
        private set => SetProperty(ref _lastUpdatedText, value);
    }

    /// <summary>Постоянное предупреждение: Windows Boot Manager не грузит Linux.</summary>
    public string WarningText =>
        "Windows Boot Manager не поддерживает загрузку Linux-дистрибутивов. " +
        "Приложение только показывает найденный GRUB и системы, которые он обслуживает; " +
        "записи в BCD не добавляются. Само меню GRUB хранится на разделе Linux, " +
        "который Windows не читает, поэтому вместо пунктов меню показаны загрузчики. " +
        "Для загрузки Linux используйте меню GRUB или загрузочное меню прошивки (обычно F12).";

    public GrubLoaderItemViewModel? SelectedLoader
    {
        get => _selectedLoader;
        set
        {
            if (!SetProperty(ref _selectedLoader, value))
            {
                return;
            }

            OnPropertyChanged(nameof(HasSelection));
            OnPropertyChanged(nameof(SelectedPath));
            OnPropertyChanged(nameof(SelectedStatus));
        }
    }

    public bool HasSelection => SelectedLoader is not null;

    public string SelectedPath => SelectedLoader?.Path ?? "—";

    public string SelectedStatus => SelectedLoader?.StatusHint ?? string.Empty;

    public override Task LoadAsync(CancellationToken cancellationToken = default) => RefreshAsync();

    public async Task RefreshAsync()
    {
        IsBusy = true;
        ClearError();

        try
        {
            var scan = await _detectionService.ScanAsync();
            ApplyScan(scan);
        }
        catch (BcdOperationException ex)
        {
            ErrorMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Не удалось выполнить поиск GRUB: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    protected override void OnIsBusyChanged()
    {
        RefreshCommand.RaiseCanExecuteChanged();
    }

    private void ApplyScan(GrubScanResult scan)
    {
        _allLoaders.Clear();
        _allLoaders.AddRange(scan.Loaders.Select(loader => new GrubLoaderItemViewModel(loader)));

        NoteText = scan.Note;
        LastUpdatedText = DateTime.Now.ToString("HH:mm:ss");

        if (!scan.Loaders.Any(loader => loader.IsStale))
        {
            // Нечего скрывать — сбрасываем фильтр, чтобы он не «залипал».
            _showStale = false;
            OnPropertyChanged(nameof(ShowStale));
        }

        RebuildVisibleLoaders();
    }

    private void RebuildVisibleLoaders()
    {
        var previousPath = SelectedLoader?.Path;

        Loaders.Clear();

        foreach (var loader in _allLoaders.Where(loader => _showStale || !loader.IsStale))
        {
            Loaders.Add(loader);
        }

        SelectedLoader = Loaders.FirstOrDefault(
                loader => string.Equals(loader.Path, previousPath, StringComparison.OrdinalIgnoreCase))
            ?? Loaders.FirstOrDefault(loader => !loader.IsStale)
            ?? Loaders.FirstOrDefault();

        var hiddenStale = _showStale ? 0 : StaleCount;

        SummaryText = _allLoaders.Count == 0
            ? "Загрузчики GRUB не найдены."
            : $"Найдено систем/загрузчиков: {_allLoaders.Count}."
              + (hiddenStale > 0 ? $" Скрыто устаревших: {hiddenStale}." : string.Empty);

        OnPropertyChanged(nameof(HasLoaders));
        OnPropertyChanged(nameof(StaleCount));
        OnPropertyChanged(nameof(HasStale));
        OnPropertyChanged(nameof(StaleToggleText));
    }
}
