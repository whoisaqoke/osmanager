namespace OsBootManager.Models.Bcd;

public enum BcdErrorKind
{
    Unknown = 0,
    AccessDenied = 1,
    FailedToStart = 2,
    Timeout = 3,
    InvalidOutput = 4,
    CommandFailed = 5,
    InvalidRequest = 6
}

/// <summary>
/// Ожидаемая ошибка работы с BCD: сообщение пригодно для показа пользователю.
/// </summary>
public sealed class BcdOperationException : Exception
{
    public BcdOperationException(
        BcdErrorKind kind,
        string message,
        string? details = null,
        Exception? innerException = null)
        : base(message, innerException)
    {
        Kind = kind;
        Details = details;
    }

    public BcdErrorKind Kind { get; }

    /// <summary>Сырой вывод bcdedit или текст исключения для диагностики.</summary>
    public string? Details { get; }
}
