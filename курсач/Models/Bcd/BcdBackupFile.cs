namespace OsBootManager.Models.Bcd;

/// <summary>
/// Файл резервной копии BCD, найденный в каталоге приложения.
/// Отображается в списке на странице «Резервное копирование».
/// </summary>
public sealed record BcdBackupFile(
    string FilePath,
    string FileName,
    DateTimeOffset CreatedAt,
    long SizeBytes,
    BcdBackupKind Kind)
{
    public string CreatedText => CreatedAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss");

    public string SizeText => SizeBytes switch
    {
        >= 1024 * 1024 => $"{SizeBytes / 1024d / 1024d:0.0} МБ",
        >= 1024 => $"{SizeBytes / 1024d:0} КБ",
        _ => $"{SizeBytes} Б"
    };

    public string KindText => Kind switch
    {
        BcdBackupKind.Manual => "Ручная копия",
        BcdBackupKind.PreImport => "Перед импортом",
        _ => "Автоэкспорт"
    };
}

public enum BcdBackupKind
{
    Automatic = 0,
    Manual = 1,
    PreImport = 2
}
