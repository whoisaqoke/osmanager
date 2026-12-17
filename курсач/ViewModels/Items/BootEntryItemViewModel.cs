using OsBootManager.Models.Bcd;

namespace OsBootManager.ViewModels.Items;

/// <summary>Пара «поле — значение» для панели подробностей.</summary>
public sealed record BcdValueItem(string Name, string Value);

/// <summary>
/// Отображаемая строка таблицы загрузочных записей.
/// Ничего не вычисляет по системе — только оформляет уже прочитанные данные BCD.
/// </summary>
public sealed class BootEntryItemViewModel
{
    private static readonly string[] PreferredValueOrder =
    {
        "identifier",
        "description",
        "device",
        "path",
        "osdevice",
        "systemroot",
        "locale",
        "inherit",
        "default",
        "displayorder",
        "timeout",
        "resumeobject",
        "recoverysequence",
        "bootmenupolicy",
        "nx",
        "hypervisorlaunchtype"
    };

    private static readonly Dictionary<string, string> ValueDisplayNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["identifier"] = "Идентификатор",
        ["description"] = "Описание",
        ["device"] = "Устройство",
        ["path"] = "Путь",
        ["osdevice"] = "Устройство ОС",
        ["systemroot"] = "Системный корень",
        ["locale"] = "Язык",
        ["inherit"] = "Наследование",
        ["default"] = "По умолчанию",
        ["displayorder"] = "Порядок отображения",
        ["toolsdisplayorder"] = "Порядок инструментов",
        ["timeout"] = "Тайм-аут",
        ["resumeobject"] = "Объект возобновления",
        ["recoverysequence"] = "Последовательность восстановления",
        ["recoveryenabled"] = "Восстановление включено",
        ["bootmenupolicy"] = "Политика меню загрузки",
        ["nx"] = "NX",
        ["hypervisorlaunchtype"] = "Тип запуска гипервизора"
    };

    public BootEntryItemViewModel(BcdEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        Identifier = entry.Identifier;
        Description = string.IsNullOrWhiteSpace(entry.Description)
            ? entry.Identifier
            : entry.Description;
        KindText = entry.Kind switch
        {
            BcdEntryKind.BootManager => "Диспетчер загрузки",
            BcdEntryKind.BootLoader => "Загрузчик ОС",
            BcdEntryKind.ResumeLoader => "Возобновление",
            _ => "Прочее"
        };

        Device = entry.Device ?? "—";
        IsCurrent = entry.IsCurrent;
        IsDefault = entry.IsDefault;
        IsBootManager = entry.Kind == BcdEntryKind.BootManager;

        Values = BuildValues(entry);
    }

    public string Identifier { get; }

    public string Description { get; }

    public string KindText { get; }

    public string Device { get; }

    public bool IsCurrent { get; }

    public bool IsDefault { get; }

    public bool IsBootManager { get; }

    public IReadOnlyList<BcdValueItem> Values { get; }

    private static IReadOnlyList<BcdValueItem> BuildValues(BcdEntry entry)
    {
        var result = new List<BcdValueItem>(entry.Values.Count);
        var added = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var key in PreferredValueOrder)
        {
            if (entry.Values.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value))
            {
                result.Add(new BcdValueItem(DisplayName(key), value));
                added.Add(key);
            }
        }

        foreach (var pair in entry.Values
                     .Where(pair => !added.Contains(pair.Key) && !string.IsNullOrWhiteSpace(pair.Value))
                     .OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase))
        {
            result.Add(new BcdValueItem(DisplayName(pair.Key), pair.Value));
        }

        return result;
    }

    private static string DisplayName(string key)
        => ValueDisplayNames.TryGetValue(key, out var name) ? name : key;
}
