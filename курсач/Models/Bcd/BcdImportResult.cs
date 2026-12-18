namespace OsBootManager.Models.Bcd;

/// <summary>
/// Результат восстановления BCD из файла.
/// Перед импортом всегда создаётся резервная копия текущего хранилища.
/// </summary>
public sealed record BcdImportResult(
    string Summary,
    string SourceFilePath,
    string PreImportBackupPath);
