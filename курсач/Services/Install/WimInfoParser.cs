using System.Globalization;
using System.Text.RegularExpressions;
using OsBootManager.Models.Install;

namespace OsBootManager.Services.Install;

/// <summary>
/// Разбор вывода <c>dism /Get-WimInfo</c>. Вывод локализован (RU/EN), поэтому метки
/// ищутся по словарю, а структура используется как основа: «Метка : значение».
/// Неизвестные строки (версия DISM, путь к файлу, итоговое сообщение) игнорируются.
/// </summary>
internal static class WimInfoParser
{
    private static readonly string[] IndexLabels = { "index", "индекс" };
    private static readonly string[] NameLabels = { "name", "имя" };
    private static readonly string[] SizeLabels = { "size", "размер" };

    private static readonly Regex NumericRun = new(@"\d[\d\s\u00A0.,]*", RegexOptions.Compiled);

    public static IReadOnlyList<WimEdition> Parse(string output)
    {
        var editions = new List<WimEdition>();
        int? index = null;
        string? name = null;
        long size = 0;

        void Flush()
        {
            if (index is not { } current)
            {
                return;
            }

            var title = string.IsNullOrWhiteSpace(name)
                ? string.Create(CultureInfo.CurrentCulture, $"Редакция {current}")
                : name!.Trim();

            editions.Add(new WimEdition(current, title, size));
        }

        foreach (var rawLine in output.Split('\n'))
        {
            var line = rawLine.Trim();
            var separator = line.IndexOf(':');

            if (separator <= 0)
            {
                continue;
            }

            var label = line[..separator].Trim();
            var value = line[(separator + 1)..].Trim();

            if (IsAny(label, IndexLabels))
            {
                Flush();

                index = int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
                    ? parsed
                    : null;

                name = null;
                size = 0;
                continue;
            }

            if (index is null)
            {
                continue;
            }

            if (IsAny(label, NameLabels))
            {
                name = value;
            }
            else if (IsAny(label, SizeLabels))
            {
                size = ParseBytes(value);
            }
        }

        Flush();
        return editions;
    }

    private static bool IsAny(string label, string[] candidates)
    {
        foreach (var candidate in candidates)
        {
            if (label.Equals(candidate, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// «Размер : 15 085 123 456 байт» → 15085123456. Разделители разрядов
    /// в разных локалях разные (пробел, запятая, точка), поэтому берём только цифры.
    /// </summary>
    private static long ParseBytes(string value)
    {
        var match = NumericRun.Match(value);

        if (!match.Success)
        {
            return 0;
        }

        var digits = new string(match.Value.Where(char.IsAsciiDigit).ToArray());

        return long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var bytes)
            ? bytes
            : 0;
    }
}
