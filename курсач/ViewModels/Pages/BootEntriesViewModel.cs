using System.Collections.ObjectModel;
using OsBootManager.Infrastructure.Mvvm;
using OsBootManager.Models.Bcd;
using OsBootManager.Services.Abstractions;
using OsBootManager.ViewModels.Items;

namespace OsBootManager.ViewModels.Pages;

/// <summary>
/// Раздел «Загрузочные записи»: только чтение реального BCD через bcdedit /enum.
/// </summary>
public sealed class BootEntriesViewModel : PageViewModelBase
{
    private readonly IBcdService _bcdService;
    private BootEntryItemViewModel? _selectedEntry;
    private string _summaryText = "Данные ещё не загружены.";
    private string _lastUpdatedText = "—";

    public BootEntriesViewModel(IBcdService bcdService)
    {
        _bcdService = bcdService ?? throw new ArgumentNullException(nameof(bcdService));
        RefreshCommand = new AsyncRelayCommand(RefreshAsync);
    }

    public override string Title => "Загрузочные записи";

    public override string Description =>
        "Записи Boot Configuration Data, прочитанные из реального хранилища через bcdedit /enum.";

    public override string Icon => "\uE8FD";

    public ObservableCollection<BootEntryItemViewModel> Entries { get; } = new();

    public AsyncRelayCommand RefreshCommand { get; }

    public string SummaryText
    {
        get => _summaryText;
        private set => SetProperty(ref _summaryText, value);
    }

    public string LastUpdatedText
    {
        get => _lastUpdatedText;
        private set => SetProperty(ref _lastUpdatedText, value);
    }

    public bool HasEntries => Entries.Count > 0;

    public BootEntryItemViewModel? SelectedEntry
    {
        get => _selectedEntry;
        set
        {
            if (SetProperty(ref _selectedEntry, value))
            {
                OnPropertyChanged(nameof(HasSelection));
            }
        }
    }

    public bool HasSelection => SelectedEntry is not null;

    public async Task RefreshAsync()
    {
        IsBusy = true;
        ClearError();

        try
        {
            var store = await _bcdService.GetStoreAsync();
            Apply(store);
        }
        catch (BcdOperationException ex)
        {
            ErrorMessage = ex.Message;
            if (Entries.Count == 0)
            {
                SummaryText = "Данные BCD не загружены.";
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Не удалось прочитать BCD: {ex.Message}";
            if (Entries.Count == 0)
            {
                SummaryText = "Данные BCD не загружены.";
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    public override Task LoadAsync(CancellationToken cancellationToken = default)
        => RefreshAsync();

    private void Apply(BcdStore store)
    {
        var previousIdentifier = SelectedEntry?.Identifier;

        Entries.Clear();
        foreach (var entry in store.Entries)
        {
            Entries.Add(new BootEntryItemViewModel(entry));
        }

        SelectedEntry = Entries.FirstOrDefault(
                             entry => string.Equals(
                                 entry.Identifier,
                                 previousIdentifier,
                                 StringComparison.OrdinalIgnoreCase))
                         ?? Entries.FirstOrDefault();

        LastUpdatedText = DateTime.Now.ToString("HH:mm:ss");
        SummaryText = BuildSummary(store);
        OnPropertyChanged(nameof(HasEntries));
    }

    private static string BuildSummary(BcdStore store)
    {
        var defaultDescription = store.DefaultEntry?.Description ?? "не определена";
        var timeout = store.TimeoutSeconds is { } seconds ? $"{seconds} с" : "не задан";

        return $"Записей: {store.BootLoaderCount} · по умолчанию: {defaultDescription} · тайм-аут: {timeout}";
    }
}
