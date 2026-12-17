namespace OsBootManager.Models.Bcd;

/// <summary>
/// Результат успешного изменения BCD.
/// Путь к резервной копии возвращается всегда: экспорт выполняется до изменения.
/// </summary>
public sealed record BcdChangeResult(
    string Summary,
    string BackupFilePath);
