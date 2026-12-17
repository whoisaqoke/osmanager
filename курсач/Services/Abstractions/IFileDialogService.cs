namespace OsBootManager.Services.Abstractions;

/// <summary>Выбор файлов резервных копий BCD через стандартные диалоги Windows.</summary>
public interface IFileDialogService
{
    /// <summary>
    /// Возвращает путь к выбранной копии для импорта или null, если выбор отменён.
    /// </summary>
    string? PickBackupFileToImport(string initialDirectory);

    /// <summary>
    /// Возвращает путь для сохранения копии или null, если выбор отменён.
    /// </summary>
    string? PickExportPath(string suggestedFileName, string initialDirectory);

    /// <summary>
    /// Возвращает путь для сохранения журнала или null, если выбор отменён.
    /// </summary>
    string? PickLogPath(string suggestedFileName, string initialDirectory);

    /// <summary>
    /// Возвращает путь к ISO-образу или null, если выбор отменён.
    /// </summary>
    string? PickIsoFile();
}
