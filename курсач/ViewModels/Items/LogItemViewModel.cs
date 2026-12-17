using OsBootManager.Models.System;

namespace OsBootManager.ViewModels.Items;

/// <summary>Строка журнала, подготовленная для таблицы.</summary>
public sealed class LogItemViewModel
{
    public LogItemViewModel(LogRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        Timestamp = record.Timestamp;
        Level = record.Level;
        Category = string.IsNullOrWhiteSpace(record.Category) ? "—" : record.Category;
        Message = record.Message;
    }

    public DateTimeOffset Timestamp { get; }

    public LogLevel Level { get; }

    public string Category { get; }

    public string Message { get; }

    public string TimeText => Timestamp.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss");

    public string LevelText => Level switch
    {
        LogLevel.Success => "Успех",
        LogLevel.Warning => "Внимание",
        LogLevel.Error => "Ошибка",
        _ => "Инфо"
    };

    public bool Matches(string? search, LogLevel? level)
    {
        if (level is not null && Level != level)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(search))
        {
            return true;
        }

        var term = search.Trim();

        return Message.Contains(term, StringComparison.CurrentCultureIgnoreCase)
            || Category.Contains(term, StringComparison.CurrentCultureIgnoreCase);
    }
}
