using System.Globalization;
using System.Text.RegularExpressions;
using OsBootManager.Models.Bcd;

namespace OsBootManager.Services.Bcd;

/// <summary>
/// Разбирает вывод bcdedit /enum.
/// Вывод локализован (RU/EN), поэтому названия полей нормализуются через словарь,
/// а идентификатор дополнительно определяется структурно по фигурным скобкам.
/// </summary>
public static class BcdParser
{
    private static readonly Regex MultiSpaceRegex = new(@"\s{2,}", RegexOptions.Compiled);
    private static readonly Regex PairRegex = new(
        @"^(?<key>[^\s]+)(?:\s+(?<value>.*))?$",
        RegexOptions.Compiled);
    private static readonly Regex IdentifierRegex = new(
        @"^\{[^}]+\}$",
        RegexOptions.Compiled);

    private static readonly Dictionary<string, string> FieldAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        // Английские названия полей.
        ["identifier"] = "identifier",
        ["description"] = "description",
        ["device"] = "device",
        ["path"] = "path",
        ["locale"] = "locale",
        ["inherit"] = "inherit",
        ["default"] = "default",
        ["displayorder"] = "displayorder",
        ["toolsdisplayorder"] = "toolsdisplayorder",
        ["timeout"] = "timeout",
        ["resumeobject"] = "resumeobject",
        ["osdevice"] = "osdevice",
        ["systemroot"] = "systemroot",

        // Русские названия полей (локализованный bcdedit).
        ["идентификатор"] = "identifier",
        ["описание"] = "description",
        ["устройство"] = "device",
        ["путь"] = "path",
        ["язык"] = "locale",
        ["языковой стандарт"] = "locale",
        ["локаль"] = "locale",
        ["наследовать"] = "inherit",
        ["по умолчанию"] = "default",
        ["порядок отображения"] = "displayorder",
        ["порядок отображения средств"] = "toolsdisplayorder",
        ["тайм-аут"] = "timeout",
        ["таймаут"] = "timeout",
        ["объект возобновления"] = "resumeobject",
        ["устройство ос"] = "osdevice",
        ["корень системы"] = "systemroot"
    };

    public static BcdStore Parse(string output)
    {
        ArgumentNullException.ThrowIfNull(output);

        var sections = SplitSections(output);
        var entries = new List<BcdEntry>();
        var bootManagerValues = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var section in sections)
        {
            var map = ToDictionary(section.Pairs);
            var identifier = GetIdentifier(map, section.Pairs);
            if (identifier is null)
            {
                continue;
            }

            var kind = DetectKind(identifier, map);
            var description = GetValue(map, "description");

            entries.Add(new BcdEntry(
                Identifier: identifier,
                Description: string.IsNullOrWhiteSpace(description) ? identifier : description,
                Kind: kind,
                Device: GetValue(map, "device"),
                Path: GetValue(map, "path"),
                Locale: GetValue(map, "locale"),
                Inherit: GetValue(map, "inherit"),
                IsCurrent: identifier.Equals("{current}", StringComparison.OrdinalIgnoreCase),
                IsDefault: false,
                Values: map));

            if (kind == BcdEntryKind.BootManager)
            {
                bootManagerValues = map;
            }
        }

        var defaultIdentifier = GetValue(bootManagerValues, "default");
        var displayOrder = SplitList(GetValue(bootManagerValues, "displayorder"));
        var timeout = ParseTimeout(GetValue(bootManagerValues, "timeout"));

        var markedEntries = entries
            .Select(entry => entry with { IsDefault = IsDefaultEntry(entry, defaultIdentifier) })
            .ToList();

        return new BcdStore(
            Entries: OrderEntries(markedEntries, displayOrder),
            DefaultIdentifier: defaultIdentifier,
            DisplayOrder: displayOrder,
            TimeoutSeconds: timeout,
            BootManagerDevice: GetValue(bootManagerValues, "device"),
            BootManagerPath: GetValue(bootManagerValues, "path"));
    }

    private static List<Section> SplitSections(string output)
    {
        var normalized = output.Replace("\r\n", "\n").Replace('\r', '\n');
        var result = new List<Section>();
        var buffer = new List<string>();

        void Flush()
        {
            if (buffer.Count == 0)
            {
                return;
            }

            if (buffer.Count >= 2 && IsSeparator(buffer[1]))
            {
                var title = buffer[0].Trim();
                var pairs = ParsePairs(buffer.Skip(2).ToList());
                if (pairs.Count > 0)
                {
                    result.Add(new Section(title, pairs));
                }
            }

            buffer.Clear();
        }

        foreach (var rawLine in normalized.Split('\n'))
        {
            var line = rawLine.TrimEnd();
            if (line.Length == 0)
            {
                Flush();
                continue;
            }

            buffer.Add(line);
        }

        Flush();
        return result;
    }

    private static bool IsSeparator(string line)
    {
        var trimmed = line.Trim();
        return trimmed.Length >= 3 && trimmed.All(character => character == '-');
    }

    private static List<KeyValuePair<string, string>> ParsePairs(IReadOnlyList<string> lines)
    {
        var pairs = new List<KeyValuePair<string, string>>();

        foreach (var line in lines)
        {
            if (line.Length == 0)
            {
                continue;
            }

            // Строка с отступом — продолжение предыдущего многозначного поля (displayorder).
            if (char.IsWhiteSpace(line[0]))
            {
                if (pairs.Count == 0)
                {
                    continue;
                }

                var continuation = line.Trim();
                if (continuation.Length == 0)
                {
                    continue;
                }

                var last = pairs[^1];
                var combined = last.Value.Length == 0
                    ? continuation
                    : last.Value + "\n" + continuation;

                pairs[^1] = new KeyValuePair<string, string>(last.Key, combined);
                continue;
            }

            if (!TrySplitPair(line, out var rawKey, out var value))
            {
                continue;
            }

            pairs.Add(new KeyValuePair<string, string>(NormalizeKey(rawKey), value));
        }

        return pairs;
    }

    private static bool TrySplitPair(string line, out string key, out string value)
    {
        key = string.Empty;
        value = string.Empty;

        // bcdedit выравнивает значения по колонке, поэтому названия полей отделены
        // двумя и более пробелами. Это же правило позволяет разбирать названия из нескольких слов.
        var separator = MultiSpaceRegex.Match(line);
        if (separator.Success && separator.Index > 0)
        {
            key = line[..separator.Index].Trim();
            value = line[(separator.Index + separator.Length)..].Trim();
            return key.Length > 0;
        }

        var match = PairRegex.Match(line);
        if (!match.Success)
        {
            return false;
        }

        key = match.Groups["key"].Value;
        value = match.Groups["value"].Success ? match.Groups["value"].Value.Trim() : string.Empty;
        return key.Length > 0;
    }

    private static string NormalizeKey(string key)
    {
        var collapsed = string.Join(' ', key.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return FieldAliases.TryGetValue(collapsed, out var alias)
            ? alias
            : collapsed.ToLowerInvariant();
    }

    private static string? GetIdentifier(
        IReadOnlyDictionary<string, string> map,
        IReadOnlyList<KeyValuePair<string, string>> pairs)
    {
        if (map.TryGetValue("identifier", out var identifier) && !string.IsNullOrWhiteSpace(identifier))
        {
            return identifier.Trim();
        }

        // Структурный резерв: первое значение секции в фигурных скобках — идентификатор.
        if (pairs.Count > 0)
        {
            var firstValue = pairs[0].Value.Trim();
            if (IdentifierRegex.IsMatch(firstValue))
            {
                return firstValue;
            }
        }

        return null;
    }

    private static BcdEntryKind DetectKind(string identifier, IReadOnlyDictionary<string, string> map)
    {
        if (identifier.Equals("{bootmgr}", StringComparison.OrdinalIgnoreCase))
        {
            return BcdEntryKind.BootManager;
        }

        var path = GetValue(map, "path");
        if (path is not null)
        {
            if (path.Contains("winresume", StringComparison.OrdinalIgnoreCase))
            {
                return BcdEntryKind.ResumeLoader;
            }

            if (path.Contains("winload", StringComparison.OrdinalIgnoreCase))
            {
                return BcdEntryKind.BootLoader;
            }
        }

        // Резерв: у загрузчика есть путь или устройство ОС.
        if (path is not null || map.ContainsKey("osdevice"))
        {
            return BcdEntryKind.BootLoader;
        }

        return BcdEntryKind.Other;
    }

    private static bool IsDefaultEntry(BcdEntry entry, string? defaultIdentifier)
    {
        if (string.IsNullOrWhiteSpace(defaultIdentifier) || entry.Kind == BcdEntryKind.BootManager)
        {
            return false;
        }

        if (defaultIdentifier.Equals("{current}", StringComparison.OrdinalIgnoreCase))
        {
            return entry.IsCurrent;
        }

        return entry.Identifier.Equals(defaultIdentifier, StringComparison.OrdinalIgnoreCase);
    }

    private static List<BcdEntry> OrderEntries(
        List<BcdEntry> entries,
        IReadOnlyList<string> displayOrder)
    {
        var result = new List<BcdEntry>(entries.Count);
        var added = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var byIdentifier = entries
            .GroupBy(entry => entry.Identifier, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

        void Add(BcdEntry? entry)
        {
            if (entry is not null && added.Add(entry.Identifier))
            {
                result.Add(entry);
            }
        }

        Add(entries.FirstOrDefault(entry => entry.Kind == BcdEntryKind.BootManager));

        foreach (var identifier in displayOrder)
        {
            byIdentifier.TryGetValue(identifier, out var entry);
            Add(entry);
        }

        foreach (var entry in entries)
        {
            Add(entry);
        }

        return result;
    }

    private static Dictionary<string, string> ToDictionary(
        IReadOnlyList<KeyValuePair<string, string>> pairs)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in pairs)
        {
            map[pair.Key] = pair.Value;
        }

        return map;
    }

    private static string? GetValue(IReadOnlyDictionary<string, string> map, string key)
        => map.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value
            : null;

    private static IReadOnlyList<string> SplitList(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return Array.Empty<string>();
        }

        // bcdedit печатает элементы списка по одному в строке с отступом,
        // но некоторые сборки выводят их через пробел — поддерживаем оба варианта.
        return value.Split(
            new[] { ' ', '\t', '\r', '\n' },
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private static int? ParseTimeout(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return int.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds)
               && seconds >= 0
            ? seconds
            : null;
    }

    private sealed record Section(
        string Title,
        IReadOnlyList<KeyValuePair<string, string>> Pairs);
}
