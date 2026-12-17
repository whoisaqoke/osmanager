using System.Globalization;

namespace OsBootManager.Infrastructure.Formatting;

/// <summary>Единое форматирование размеров в интерфейсе.</summary>
public static class SizeFormatter
{
    private const double Kilobyte = 1024d;
    private const double Megabyte = Kilobyte * 1024;
    private const double Gigabyte = Megabyte * 1024;

    public static string Format(long bytes)
    {
        if (bytes <= 0)
        {
            return "0 МБ";
        }

        if (bytes >= Gigabyte)
        {
            return string.Create(CultureInfo.CurrentCulture, $"{bytes / Gigabyte:0.##} ГБ");
        }

        if (bytes >= Megabyte)
        {
            return string.Create(CultureInfo.CurrentCulture, $"{bytes / Megabyte:0} МБ");
        }

        return string.Create(CultureInfo.CurrentCulture, $"{Math.Max(1, bytes / Kilobyte):0} КБ");
    }
}
