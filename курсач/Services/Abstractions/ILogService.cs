using OsBootManager.Models.System;

namespace OsBootManager.Services.Abstractions;

public interface ILogService
{
    IReadOnlyList<LogRecord> Entries { get; }

    /// <summary>Каталог файлов журнала приложения.</summary>
    string LogDirectory { get; }

    event EventHandler<LogRecord>? EntryAdded;

    void Write(LogLevel level, string category, string message);

    void Clear();
}
