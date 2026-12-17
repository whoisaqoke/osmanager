namespace OsBootManager.Models.Bcd;

/// <summary>
/// Разобранный снимок хранилища BCD.
/// </summary>
public sealed record BcdStore(
    IReadOnlyList<BcdEntry> Entries,
    string? DefaultIdentifier,
    IReadOnlyList<string> DisplayOrder,
    int? TimeoutSeconds,
    string? BootManagerDevice,
    string? BootManagerPath)
{
    public BcdEntry? BootManager =>
        Entries.FirstOrDefault(entry => entry.Kind == BcdEntryKind.BootManager);

    public BcdEntry? DefaultEntry =>
        Entries.FirstOrDefault(entry => entry.IsDefault);

    /// <summary>Количество загрузочных записей без служебного диспетчера загрузки.</summary>
    public int BootLoaderCount =>
        Entries.Count(entry => entry.Kind != BcdEntryKind.BootManager);

    /// <summary>Сырое значение displaybootmenu у {bootmgr}; null, если параметр не задан.</summary>
    public string? DisplayBootMenuValue => GetBootManagerValue("displaybootmenu");

    /// <summary>
    /// Сырое значение bootmenupolicy у загрузчика ОС; null, если параметр не задан.
    /// Элемент относится к загрузчику (BcdOSLoaderInteger_BootMenuPolicy), а не к {bootmgr}.
    /// </summary>
    public string? BootMenuPolicyValue => GetBootLoaderValue("bootmenupolicy");

    /// <summary>
    /// Загрузчик, к которому применяется политика меню: текущая запись, иначе запись по умолчанию,
    /// иначе единственный загрузчик в хранилище. Если загрузчиков несколько и ни один не опознан,
    /// возвращается null — изменять наугад чужую систему нельзя.
    /// </summary>
    public BcdEntry? PolicyTargetEntry
    {
        get
        {
            var current = Entries.FirstOrDefault(
                entry => entry.IsCurrent && entry.Kind == BcdEntryKind.BootLoader);

            if (current is not null)
            {
                return current;
            }

            if (DefaultEntry is { Kind: BcdEntryKind.BootLoader } defaultEntry)
            {
                return defaultEntry;
            }

            var loaders = Entries.Where(entry => entry.Kind == BcdEntryKind.BootLoader).ToList();
            return loaders.Count == 1 ? loaders[0] : null;
        }
    }

    private string? GetBootManagerValue(string key)
        => BootManager is { } bootManager
           && bootManager.Values.TryGetValue(key, out var value)
           && !string.IsNullOrWhiteSpace(value)
            ? value
            : null;

    private string? GetBootLoaderValue(string key)
        => PolicyTargetEntry is { } loader
           && loader.Values.TryGetValue(key, out var value)
           && !string.IsNullOrWhiteSpace(value)
            ? value
            : null;
}
