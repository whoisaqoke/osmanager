namespace OsBootManager.Models.System;

public enum LogLevel
{
    Info = 0,
    Success = 1,
    Warning = 2,
    Error = 3
}

/// <summary>Запись журнала приложения.</summary>
public sealed record LogRecord(
    DateTimeOffset Timestamp,
    LogLevel Level,
    string Category,
    string Message);
